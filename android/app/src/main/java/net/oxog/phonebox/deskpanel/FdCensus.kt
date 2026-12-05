package net.oxog.phonebox.deskpanel

import java.io.File

/**
 * #1035: some phones stop an app that holds more than about 5000 open file descriptors, and one panel reached that
 * after hours with its computer off. The code paths that reach the agent all close what they open, so the leak may sit
 * below the app (the network stack, WebView, graphics). This counts the process's own descriptors by kind so that
 * `adb logcat -s PhoneBox` can show which kind grows: kinds and counts only, never a path (a file path can name the
 * user's data).
 */
object FdCensus {
    /** Log once the process holds this many descriptors, then again at every [REPORT_STEP] more. */
    const val FIRST_REPORT = 1000
    const val REPORT_STEP = 500

    /** The kind of one `/proc/self/fd` entry, from the target its link points at. */
    fun kindOf(target: String): String = when {
        target.startsWith("socket:") -> "socket"
        target.startsWith("pipe:") -> "pipe"
        target.startsWith("anon_inode:") -> when (target.removePrefix("anon_inode:").trim('[', ']')) {
            "eventfd" -> "eventfd"
            "eventpoll" -> "epoll"
            "sync_file", "sync_fence" -> "sync"
            "dmabuf" -> "dmabuf"
            else -> "anon"
        }
        target.startsWith("/dev/ashmem") || target.startsWith("/memfd:") -> "memory"
        target.startsWith("/dmabuf") -> "dmabuf"
        target.startsWith("/dev/") -> "device"
        else -> "file"
    }

    /** Counts the entries of [dir] by kind; one whose link can't be read still counts, as "unknown". */
    fun take(dir: File = File("/proc/self/fd"), readLink: (String) -> String = { android.system.Os.readlink(it) }): Map<String, Int> {
        val counts = HashMap<String, Int>()
        for (name in dir.list() ?: return counts) {
            val kind = try { kindOf(readLink(File(dir, name).path)) } catch (_: Exception) { "unknown" }
            counts[kind] = (counts[kind] ?: 0) + 1
        }
        return counts
    }

    /** "1234 (socket 1100, pipe 80, …)": the total, then each kind, most first. */
    fun summary(counts: Map<String, Int>): String =
        "${counts.values.sum()} (" + counts.entries.sortedWith(compareByDescending<Map.Entry<String, Int>> { it.value }.thenBy { it.key })
            .joinToString(", ") { "${it.key} ${it.value}" } + ")"

    /**
     * #1291: before Android 10 a process may hold only about 1024 descriptors, so a climb there is logged from
     * [EARLY_FIRST_REPORT] in steps of [EARLY_REPORT_STEP], well before the limit stops the app.
     */
    const val EARLY_FIRST_REPORT = 400
    const val EARLY_REPORT_STEP = 100

    /** Decides when a census is worth a log line: at [first] descriptors, then at every [step] more. */
    class Watch(first: Int = FIRST_REPORT, private val step: Int = REPORT_STEP) {
        private var next = first

        companion object {
            /** The marks for a phone on [sdk]: earlier and closer together before Android 10 (API 29). */
            fun forSdk(sdk: Int) = if (sdk < 29) Watch(EARLY_FIRST_REPORT, EARLY_REPORT_STEP) else Watch()
        }

        /** The summary to log for [counts], or null when the total has not reached the next mark. */
        @Synchronized fun check(counts: Map<String, Int>): String? {
            val total = counts.values.sum()
            if (total < next) return null
            while (next <= total) next += step
            return summary(counts)
        }
    }
}
