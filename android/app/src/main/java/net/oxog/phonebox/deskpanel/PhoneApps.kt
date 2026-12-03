package net.oxog.phonebox.deskpanel

import android.content.BroadcastReceiver
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.PackageManager
import android.content.pm.ResolveInfo
import android.content.res.Configuration
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.drawable.Drawable
import android.os.Build
import android.os.SystemClock
import android.util.AtomicFile
import android.webkit.WebResourceResponse
import androidx.webkit.WebViewAssetLoader
import org.json.JSONArray
import org.json.JSONObject
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.File
import java.io.IOException
import java.util.concurrent.ExecutorService
import java.util.concurrent.Executors
import java.util.concurrent.RejectedExecutionException
import java.util.concurrent.atomic.AtomicBoolean

/**
 * The phone's own apps and icons, without the computer or network. Nothing here leaves the phone: the list goes to the
 * panel's page only, and the icons stay in cacheDir/phoneicons, served to the panel by [IconHandler].
 *
 * The page asks through a synchronous bridge call, which holds its script until the call returns, so [list] only hands
 * over the last list. Reading the apps and drawing their icons happens on a thread of its own: when the list is missing,
 * older than [MAX_AGE_MS] or an app was installed, changed or removed. [onChange] then tells the page to ask again.
 * An icon is drawn again only when its app was updated or the screen density or night mode changed, and the icons of
 * apps that are gone are deleted, so the cache holds one small PNG per launcher app at most.
 */
class PhoneApps(context: Context, private val onChange: () -> Unit) {

    private val app = context.applicationContext
    private val pm get() = app.packageManager
    private val iconDir = iconDir(app)
    private val worker: ExecutorService = Executors.newSingleThreadExecutor { r -> Thread(r, "phone-apps").apply { isDaemon = true } }
    private val running = AtomicBoolean(false)
    private val closed = AtomicBoolean(false)
    @Volatile private var snapshot: String? = null
    @Volatile private var snapshotAt = 0L
    @Volatile private var stale = true
    @Volatile private var askedAt = 0L
    private var receiver: BroadcastReceiver? = null

    /** The last list as a JSON array, or "null" until the first one is ready; a stale list starts a refresh. */
    fun list(): String {
        askedAt = SystemClock.elapsedRealtime()
        watchPackages()
        if (stale || snapshot == null || SystemClock.elapsedRealtime() - snapshotAt > MAX_AGE_MS) refresh()
        return snapshot ?: "null"
    }

    /**
     * Start [pkg]'s launcher activity, if [pkg] is a launcher app on the phone now. The page gives a package name only,
     * never an intent or a component: the activity comes from a fresh query of that package's launcher entries.
     */
    fun launch(pkg: String): Boolean {
        if (!PhoneAppRules.isPackageName(pkg) || pkg == app.packageName) return false
        return try {
            val intent = Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER).setPackage(pkg)
            @Suppress("DEPRECATION")
            val entries = pm.queryIntentActivities(intent, 0).filter(::launchable)
                .map { it.activityInfo.packageName to it.activityInfo.name }
            val activity = PhoneAppRules.launchActivity(pkg, app.packageName, entries) ?: return false
            // The application context, which is safe off the main thread, starts the app in a task of its own, as a
            // launcher does; a second tap brings that task forward instead of stacking another copy on the panel.
            app.startActivity(Intent.makeMainActivity(ComponentName(pkg, activity))
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_RESET_TASK_IF_NEEDED))
            true
        } catch (_: Exception) { false }
    }

    /** Stop watching for app changes and stop the refresh thread (the activity is going away). */
    fun close() {
        if (!closed.compareAndSet(false, true)) return
        synchronized(this) { receiver?.let { runCatching { app.unregisterReceiver(it) } }; receiver = null }
        worker.shutdownNow()
    }

    /**
     * Installs, updates and removals mark the list stale, so a new app shows up without waiting for [MAX_AGE_MS]. Only
     * while a widget asks: a widget asks every ten minutes, so when no ask came for [WATCH_MS] (the widget was removed,
     * or its page is gone) the next broadcast unregisters the receiver and reads nothing; the next ask registers it again.
     */
    @Synchronized
    private fun watchPackages() {
        if (receiver != null || closed.get()) return
        val r = object : BroadcastReceiver() {
            override fun onReceive(context: Context, intent: Intent) {
                if (unwatchIfUnasked(this)) return
                stale = true
                refresh()
            }
        }
        val filter = IntentFilter().apply {
            addAction(Intent.ACTION_PACKAGE_ADDED)
            addAction(Intent.ACTION_PACKAGE_REMOVED)
            addAction(Intent.ACTION_PACKAGE_CHANGED)
            addDataScheme("package")
        }
        try {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) app.registerReceiver(r, filter, Context.RECEIVER_NOT_EXPORTED)
            else app.registerReceiver(r, filter)
            receiver = r
        } catch (_: Exception) { } // the list still refreshes by age
    }

    /**
     * Unregisters [r] when no widget asked for [WATCH_MS]. The age is read under the same monitor as [watchPackages], so
     * an ask that renews [askedAt] meanwhile either keeps this receiver or registers a new one after it.
     */
    @Synchronized
    private fun unwatchIfUnasked(r: BroadcastReceiver): Boolean {
        if (receiver !== r || SystemClock.elapsedRealtime() - askedAt <= WATCH_MS) return false
        runCatching { app.unregisterReceiver(r) }
        receiver = null
        return true
    }

    private fun refresh() {
        if (closed.get() || !running.compareAndSet(false, true)) return
        try {
            worker.execute {
                try {
                    stale = false
                    val json = read()
                    val changed = json != snapshot
                    snapshot = json
                    snapshotAt = SystemClock.elapsedRealtime()
                    if (changed && !closed.get()) onChange()
                } catch (_: Exception) {
                    failed()
                } catch (_: OutOfMemoryError) {
                    failed()
                } finally {
                    running.set(false)
                }
                // a change that arrived while this read was running
                if (stale) refresh()
            }
        } catch (_: RejectedExecutionException) { running.set(false) }
    }

    /** A first read that failed answers an empty list, so the page does not wait for one; a later failure keeps the last list. */
    private fun failed() {
        if (snapshot != null) return
        snapshot = "[]"
        snapshotAt = SystemClock.elapsedRealtime()
        if (!closed.get()) onChange()
    }

    /** Exported launcher activities of other apps that PhoneBox may start; queryIntentActivities leaves out disabled ones. */
    private fun launchable(info: ResolveInfo): Boolean {
        val activity = info.activityInfo ?: return false
        val permission = activity.permission
        return activity.packageName != app.packageName && PhoneAppRules.isPackageName(activity.packageName) && activity.exported &&
            (permission.isNullOrEmpty() || pm.checkPermission(permission, app.packageName) == PackageManager.PERMISSION_GRANTED)
    }

    /** One entry per app (the same query as the phone bridge's app list, so no QUERY_ALL_PACKAGES), its icon brought up to date. */
    private fun read(): String {
        val intent = Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER)
        @Suppress("DEPRECATION")
        val infos = pm.queryIntentActivities(intent, 0).filter(::launchable)
            .sortedBy { it.activityInfo.name }.distinctBy { it.activityInfo.packageName }
        val versions = updateIcons(infos)
        val apps = infos.map { info ->
            val pkg = info.activityInfo.packageName
            val label = runCatching { info.loadLabel(pm)?.toString()?.trim() }.getOrNull().orEmpty().ifEmpty { pkg }
            JSONObject().put("id", pkg).put("name", label).apply { versions[pkg]?.let { put("iconVersion", it) } }
        }.sortedWith { a, b -> a.getString("name").compareTo(b.getString("name"), ignoreCase = true) }
        return JSONArray(apps).toString()
    }

    /**
     * Draw the icons that are missing or out of date and delete the files of apps no longer listed. The version of an
     * icon is what it was drawn from (the app's last update, its activity, the density and night mode); the page puts it
     * in the icon's address, so a redrawn icon is fetched again. Returns the version of every icon on disk.
     */
    private fun updateIcons(infos: List<ResolveInfo>): Map<String, String> {
        val config = app.resources.configuration
        val look = "${config.densityDpi}-${config.uiMode and Configuration.UI_MODE_NIGHT_MASK}"
        val index = File(iconDir, INDEX)
        val known = synchronized(ICON_LOCK) { readIndex(index) }
        val versions = LinkedHashMap<String, String>()
        for (info in infos) {
            if (closed.get()) break
            val pkg = info.activityInfo.packageName
            @Suppress("DEPRECATION")
            val updated = runCatching { pm.getPackageInfo(pkg, 0).lastUpdateTime }.getOrDefault(0L)
            val version = "$updated-${info.activityInfo.name.hashCode().toUInt().toString(36)}-$look"
            val file = File(iconDir, "$pkg.png")
            if (known[pkg] == version && file.isFile) { versions[pkg] = version; continue }
            // drawn outside the lock, so the panel can keep loading the other icons meanwhile
            val png = try { renderPng(info.loadIcon(pm)) } catch (_: Exception) { null } catch (_: OutOfMemoryError) { null }
            synchronized(ICON_LOCK) {
                val atomic = AtomicFile(file)
                if (png == null) { atomic.delete(); return@synchronized } // the page shows the name's first letter
                try {
                    if (!iconDir.isDirectory && !iconDir.mkdirs()) throw IOException("Cannot create the phone icon folder")
                    val out = atomic.startWrite()
                    try { out.write(png); atomic.finishWrite(out) } catch (e: Exception) { atomic.failWrite(out); throw e }
                    versions[pkg] = version
                } catch (_: Exception) { atomic.delete() }
            }
        }
        synchronized(ICON_LOCK) {
            if (!closed.get()) PhoneAppRules.staleIconFiles(iconDir.list()?.toList().orEmpty(), versions.keys, INDEX)
                .forEach { File(iconDir, it).delete() }
            if (iconDir.isDirectory) writeIndex(index, versions)
        }
        return versions
    }

    private fun readIndex(file: File): Map<String, String> = try {
        val o = JSONObject(AtomicFile(file).readFully().toString(Charsets.UTF_8))
        o.keys().asSequence().associateWith { o.getString(it) }
    } catch (_: Exception) { emptyMap() }

    private fun writeIndex(file: File, versions: Map<String, String>) {
        val atomic = AtomicFile(file)
        val out = try { atomic.startWrite() } catch (_: IOException) { return }
        try { out.write(JSONObject(versions as Map<*, *>).toString().toByteArray()); atomic.finishWrite(out) } catch (_: Exception) { atomic.failWrite(out) }
    }

    private fun renderPng(drawable: Drawable): ByteArray? {
        val size = ICON_PX
        val bitmap = Bitmap.createBitmap(size, size, Bitmap.Config.ARGB_8888)
        try {
            val canvas = Canvas(bitmap)
            // Keep regular, alias and adaptive icons centered without changing their proportions.
            val w = drawable.intrinsicWidth.takeIf { it > 0 } ?: size
            val h = drawable.intrinsicHeight.takeIf { it > 0 } ?: size
            val scale = minOf(size.toFloat() / w, size.toFloat() / h)
            val dw = (w * scale).toInt().coerceAtLeast(1)
            val dh = (h * scale).toInt().coerceAtLeast(1)
            drawable.setBounds((size - dw) / 2, (size - dh) / 2, (size - dw) / 2 + dw, (size - dh) / 2 + dh)
            drawable.draw(canvas)
            val out = ByteArrayOutputStream()
            return if (bitmap.compress(Bitmap.CompressFormat.PNG, 100, out)) out.toByteArray() else null
        } finally {
            bitmap.recycle()
        }
    }

    /**
     * Serves /phoneicons/<package>.png from the icon folder: a package name only, never a path or another file. An icon
     * that is not there (the system cleared the cache) is an empty 204, not an error status: WebView can report a failed
     * load as a console error with its address, and the panel writes console errors to the log.
     */
    class IconHandler(private val dir: File) : WebViewAssetLoader.PathHandler {
        override fun handle(path: String): WebResourceResponse? {
            val pkg = PhoneAppRules.iconPackage(path) ?: return null
            val png = try {
                // Copy under the lock so the response does not share a file with the next redraw.
                synchronized(ICON_LOCK) { File(dir, "$pkg.png").takeIf { it.isFile }?.let { AtomicFile(it).readFully() } }
            } catch (_: Exception) { null } catch (_: OutOfMemoryError) { null }
            return if (png == null) WebResourceResponse("image/png", null, 204, "No Content", HEADERS, ByteArrayInputStream(ByteArray(0)))
            else WebResourceResponse("image/png", null, 200, "OK", HEADERS, ByteArrayInputStream(png))
        }

        private companion object {
            val HEADERS = mapOf("Cache-Control" to "no-store", "X-Content-Type-Options" to "nosniff")
        }
    }

    companion object {
        private const val ICON_PX = 96
        private const val INDEX = "versions.json"
        /**
         * Read the list again after this long even without a package broadcast (a language change renames apps); shorter
         * than the page's ten-minute ask, so each ask starts a read.
         */
        private const val MAX_AGE_MS = 5 * 60_000L
        /** How long after the last ask the package broadcasts still count: longer than the widget's ten-minute ask. */
        private const val WATCH_MS = 12 * 60_000L
        // Shared across Activity recreation; icon files are read and written only under it.
        private val ICON_LOCK = Any()
        fun iconDir(context: Context): File = File(context.cacheDir, "phoneicons")
    }
}

/** The rules of [PhoneApps] that need no Android, kept apart so the unit tests can check them. */
object PhoneAppRules {
    private val PACKAGE = Regex("[A-Za-z0-9_]+(\\.[A-Za-z0-9_]+)+")

    /** An Android package name: dot-separated parts of letters, digits and underscores; nothing a path could use. */
    fun isPackageName(s: String): Boolean = s.length <= 255 && PACKAGE.matches(s)

    /**
     * The activity to start for [pkg], picked from [entries] (package to activity, from the launcher query): null when
     * [pkg] is not a package name, is PhoneBox itself or has no launcher entry. With several entries, the same one the
     * list shows (the first by name).
     */
    fun launchActivity(pkg: String, ownPackage: String, entries: List<Pair<String, String>>): String? {
        if (!isPackageName(pkg) || pkg == ownPackage) return null
        return entries.filter { it.first == pkg }.map { it.second }.minOrNull()
    }

    /** The package of an icon request path ("<package>.png", with or without a leading slash), or null. */
    fun iconPackage(path: String): String? {
        val name = path.removePrefix("/")
        if (!name.endsWith(".png")) return null
        return name.removeSuffix(".png").takeIf(::isPackageName)
    }

    /** Files of the icon folder to delete: everything but the current apps' icons and the version index. */
    fun staleIconFiles(files: List<String>, packages: Set<String>, index: String): List<String> =
        files.filter { it != index && iconPackage(it)?.takeIf { pkg -> pkg in packages } == null }
}
