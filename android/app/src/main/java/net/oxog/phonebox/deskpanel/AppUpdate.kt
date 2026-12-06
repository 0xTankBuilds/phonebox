package net.oxog.phonebox.deskpanel

import android.app.ActivityManager
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.PackageInfo
import android.content.pm.PackageInstaller
import android.net.Uri
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import org.json.JSONObject
import java.io.File
import java.io.InputStream
import java.util.concurrent.Executors

/**
 * Updates this app over the paired link (#1274), for a phone whose USB port only charges: the agent installs the app
 * over adb only while USB carries data. The agent hands over the release APK it checked against SHA256SUMS
 * (GET /api/app/apk, which serves nothing else), and Android's package installer asks the user to confirm.
 *
 * Android installs it only over an app signed with the same key; before handing it over, this also checks that the
 * file is this app and a newer version of it, so a wrong file never reaches the installer's dialog.
 *
 * States go to the panel through [onState]:
 *  - "downloading": getting the APK from the computer;
 *  - "confirm": the installer's dialog was opened; cleared ("idle") when the panel comes back or after [CONFIRM_MS];
 *  - "pinned": the panel is pinned (screen pinning), which keeps both the "Install unknown apps" screen and the
 *    installer's dialog from showing, without an error: unpin it and tap again;
 *  - "permission": the "Install unknown apps" screen was opened: allow it and tap again;
 *  - "preparing": the computer is still fetching the APK: tap again in a minute;
 *  - "none": the computer has no newer app; "failed"; "idle": over, nothing to say (the user cancelled).
 */
class AppUpdate(context: Context, private val link: AgentLink) {

    private val context: Context = context.applicationContext

    private val worker = Executors.newSingleThreadExecutor()

    // the agent's response being read, closed by [close] so a teardown ends a download blocked on it
    @Volatile private var body: InputStream? = null
    @Volatile private var closed = false

    /** Starts the update unless one is running. Returns at once; the outcome arrives through [onState]. */
    fun start() {
        // a download in progress is not started twice, however long it takes; see [UpdateAttempts]
        val attempt = attempts.begin() ?: return
        try {
            worker.execute {
                val state = try { run(attempt) } catch (_: Exception) { "failed" }
                // "installing": the installer owns it now and reports through [Receiver]
                if (state == "installing") attempts.installing(attempt) else finish(state, attempt)
            }
        } catch (_: java.util.concurrent.RejectedExecutionException) { finish("idle", attempt) }
    }

    /**
     * The activity is gone: no new attempt starts, and a download in progress ends now instead of reading on. Closing
     * the response's stream makes a read blocked on it throw (at the latest the 30-second read timeout does).
     */
    fun close() {
        closed = true
        worker.shutdownNow()
        runCatching { body?.close() }
    }

    private fun run(attempt: Int): String {
        if (pinned()) return "pinned"
        // Android 8+: installing needs the user's per-app "Install unknown apps" switch. Opening it here (and not in the
        // middle of the install) lets the user come back to the panel and tap the update again.
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O && !context.packageManager.canRequestPackageInstalls()) {
            val settings = Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:${context.packageName}"))
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            return try { context.startActivity(settings); "permission" } catch (_: Exception) { "failed" }
        }
        onState?.invoke("downloading")
        val file = File(context.cacheDir, APK_NAME)
        // the session holds its own copy once written: the file goes, whatever happens
        try {
            val began = System.currentTimeMillis()
            val reply = link.request("GET", "/api/app/apk", READ_TIMEOUT_MS)
            reply.body.use { body ->
                this.body = body
                if (closed) return "idle"                              // torn down while connecting
                if (reply.code == 404) return "none"
                // the agent answers at once while it fetches the APK from GitHub, instead of keeping the phone waiting
                if (reply.code == 503)
                    return if (runCatching { JSONObject(body.bufferedReader().readText()).optBoolean("preparing") }.getOrDefault(false)) "preparing" else "failed"
                if (reply.code != 200) return "failed"
                val whole = file.outputStream().use { out -> copyApkBody(body, out, MAX_APK_BYTES, began + DOWNLOAD_MS) { closed } }
                if (!whole) return "failed"
            }
            this.body = null
            if (closed || !isNewerSelf(file)) return "failed"
            install(file, attempt)
            return "installing"
        } finally {
            body = null
            file.delete()
        }
    }

    /** Screen pinning (the panel's Pin option, startLockTask) is on. */
    private fun pinned(): Boolean {
        val am = context.getSystemService(Context.ACTIVITY_SERVICE) as? ActivityManager ?: return false
        return if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.M) am.lockTaskModeState != ActivityManager.LOCK_TASK_MODE_NONE
        else @Suppress("DEPRECATION") am.isInLockTaskMode
    }

    /** The file is this app (same package name) and a newer version than the one running. */
    private fun isNewerSelf(file: File): Boolean {
        val pm = context.packageManager
        @Suppress("DEPRECATION")
        val archive = pm.getPackageArchiveInfo(file.path, 0) ?: return false
        val installed = pm.getPackageInfo(context.packageName, 0)
        return archive.packageName == context.packageName && versionCode(archive) > versionCode(installed)
    }

    private fun install(file: File, attempt: Int) {
        val installer = context.packageManager.packageInstaller
        val params = PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL)
            .apply { setAppPackageName(context.packageName) }
        val id = installer.createSession(params)
        try {
            installer.openSession(id).use { session ->
                file.inputStream().use { input ->
                    session.openWrite(APK_NAME, 0, file.length()).use { out ->
                        input.copyTo(out)
                        session.fsync(out)
                    }
                }
                // mutable from Android 12: the installer adds its status and the confirmation intent to it
                val flags = PendingIntent.FLAG_UPDATE_CURRENT or (if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) PendingIntent.FLAG_MUTABLE else 0)
                // tagged with this attempt, so a late answer for an earlier session never ends a newer attempt
                val intent = Intent(context, Receiver::class.java).setAction(ACTION_STATUS).putExtra(EXTRA_ATTEMPT, attempt)
                val status = PendingIntent.getBroadcast(context, id, intent, flags)
                session.commit(status.intentSender)
            }
        } catch (e: Exception) {
            // also when openSession itself fails: a session left open keeps its copy of the APK until Android drops it
            runCatching { installer.abandonSession(id) }
            throw e
        }
    }

    /** The installer's answer for a committed session (declared in the manifest, not exported). */
    class Receiver : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            if (intent.action != ACTION_STATUS) return
            val attempt = intent.getIntExtra(EXTRA_ATTEMPT, -1)
            if (!attempts.isCurrent(attempt)) return                           // an earlier session's answer: a newer attempt owns the state
            when (intent.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE)) {
                PackageInstaller.STATUS_PENDING_USER_ACTION -> {
                    @Suppress("DEPRECATION")
                    val confirm = intent.getParcelableExtra<Intent>(Intent.EXTRA_INTENT)
                    if (confirm == null) { finish("failed", attempt); return }
                    awaitConfirmation(attempt)
                    try { context.startActivity(confirm.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) } catch (_: Exception) { finish("failed", attempt) }
                }
                // on success Android replaces the app and ends this process; nothing to show
                PackageInstaller.STATUS_SUCCESS -> finish("idle", attempt)
                PackageInstaller.STATUS_FAILURE_ABORTED -> finish("idle", attempt) // the user said no in the installer's dialog
                else -> finish("failed", attempt)
            }
        }
    }

    companion object {
        private const val APK_NAME = "PhoneBox-update.apk"
        private const val ACTION_STATUS = "net.oxog.phonebox.deskpanel.APP_UPDATE_STATUS"
        private const val EXTRA_ATTEMPT = "net.oxog.phonebox.deskpanel.APP_UPDATE_ATTEMPT"
        /** Per read: the agent answers at once (it never fetches from GitHub inside the request), and the APK is ~3 MB. */
        private const val READ_TIMEOUT_MS = 30_000
        /** The release APK is about 3 MB; a body far larger than any release is no APK of ours. */
        private const val MAX_APK_BYTES = 100L * 1024 * 1024
        /** The whole download, however it trickles in: the ~3 MB APK comes over the local network in seconds. */
        private const val DOWNLOAD_MS = 300_000L
        /** Past any attempt that is still running: the download's bound plus a read and the install session. */
        private const val RUNNING_STALE_MS = DOWNLOAD_MS + 2 * READ_TIMEOUT_MS + 60_000L
        /** Only the safety for an installer's answer that never arrives: a new tap is then allowed again. */
        private const val INSTALLING_MS = 180_000L
        /** How long the panel says "confirm on the screen" when the installer's dialog never answers. */
        private const val CONFIRM_MS = 120_000L

        /** Set by the panel's activity; called on any thread. */
        @Volatile var onState: ((String) -> Unit)? = null

        // per process: the installer's answer can arrive after the activity that started it is gone
        private val attempts = UpdateAttempts(RUNNING_STALE_MS, INSTALLING_MS)
        private val main by lazy { Handler(Looper.getMainLooper()) }

        /** Ends [attempt]; nothing happens when a newer attempt has started since, which owns the state now. */
        private fun finish(state: String, attempt: Int) {
            if (attempts.end(attempt)) onState?.invoke(state)
        }

        private fun awaitConfirmation(attempt: Int) {
            if (!attempts.confirming(attempt)) return
            onState?.invoke("confirm")
            // a dialog that never shows or never answers must not leave "confirm on the screen" up for good
            main.postDelayed({ if (attempts.confirmingAttempt() == attempt) finish("idle", attempt) }, CONFIRM_MS)
        }

        /**
         * The panel is back in front: the installer's dialog was answered or left (on success Android ends this
         * process first), so "confirm on the screen" goes.
         */
        fun onPanelResumed() {
            attempts.confirmingAttempt()?.let { finish("idle", it) }
        }

        @Suppress("DEPRECATION")
        private fun versionCode(info: PackageInfo): Long =
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) info.longVersionCode else info.versionCode.toLong()
    }
}
