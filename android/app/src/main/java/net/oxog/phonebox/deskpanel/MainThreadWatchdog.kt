package net.oxog.phonebox.deskpanel

/**
 * #1291: notices a main thread that stops answering. [tick] runs on a thread of its own every few seconds: it posts a
 * beat to the main thread and, when the last beat is older than [stallMs], calls [report] once for that stall with how
 * long the main thread has been silent. The next beat that gets through ends the stall, so a later one is reported
 * again. The phone's own ANR handling stays as it is; this only puts in the log what `kill -3` would show, for a phone
 * where nobody can run that.
 */
class MainThreadWatchdog(
    private val now: () -> Long,
    private val post: (Runnable) -> Unit,
    private val report: (silentMs: Long) -> Unit,
    private val stallMs: Long = STALL_MS,
) {
    // The tick's decision and a beat's reset take the same lock, so a beat that runs while a tick decides can't have
    // its reset overwritten by that tick. [report] runs outside it: logging stacks must not hold up the next beat.
    private val lock = Any()
    private var lastBeat = now()
    private var reported = false

    fun tick() {
        val stall = synchronized(lock) {
            val silent = now() - lastBeat
            if (silent >= stallMs && !reported) { reported = true; silent } else -1L
        }
        if (stall >= 0) report(stall)
        post(Runnable {
            synchronized(lock) {
                lastBeat = now()
                reported = false
            }
        })
    }

    companion object {
        /** How often [tick] should run, and how long a silent main thread is a stall. */
        const val TICK_MS = 5_000L
        const val STALL_MS = 20_000L

        /** The stack of [thread] as log lines, at most [max] frames. */
        fun stack(thread: Thread, max: Int = 40): String {
            val frames = thread.stackTrace
            val shown = frames.take(max).joinToString("\n") { "    at $it" }
            return "${thread.name} (${thread.state})\n$shown" + if (frames.size > max) "\n    … ${frames.size - max} more" else ""
        }
    }
}
