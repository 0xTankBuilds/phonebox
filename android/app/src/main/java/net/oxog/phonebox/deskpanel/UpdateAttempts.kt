package net.oxog.phonebox.deskpanel

import java.io.InputStream
import java.io.OutputStream

/**
 * Copies the APK's body from the agent into [out] for [AppUpdate]. False when it is larger than [maxBytes], when it is
 * still coming at [deadline] (a body that keeps trickling in never trips the per-read timeout, so the whole download
 * is bounded too), or when [stop] says the activity is gone. A read blocked on the stream ends when it is closed.
 */
internal fun copyApkBody(body: InputStream, out: OutputStream, maxBytes: Long, deadline: Long,
                         now: () -> Long = System::currentTimeMillis, stop: () -> Boolean): Boolean {
    val buffer = ByteArray(64 * 1024)
    var total = 0L
    while (true) {
        val n = body.read(buffer)
        if (n < 0) return true
        total += n
        if (total > maxBytes || stop() || now() > deadline) return false
        out.write(buffer, 0, n)
    }
}

/**
 * Which attempt of the app's own update over the paired link (#1274) owns the panel's state, kept apart from Android
 * so its rules have unit tests. [AppUpdate] keeps one per process: the installer's answer can arrive after the activity
 * that started the attempt is gone.
 *
 *  - A download is never started twice: an attempt holds RUNNING until its worker ends it. [runningStaleMs] only
 *    covers an attempt whose worker never ran (shut down with the activity); a running one is bounded well below it.
 *  - A committed one (INSTALLING) waits for the installer's answer, with [installingMs] as the safety for an answer
 *    that never comes.
 *  - A tap while the installer's dialog is up (CONFIRM), or was left without an answer, starts a new attempt.
 *  - Every end and every installer answer names its attempt; one for an earlier attempt changes nothing.
 */
internal class UpdateAttempts(
    private val runningStaleMs: Long,
    private val installingMs: Long,
    private val now: () -> Long = System::currentTimeMillis,
) {
    enum class Phase { IDLE, RUNNING, INSTALLING, CONFIRM }

    private var phase = Phase.IDLE
    private var startedAt = 0L
    private var token = 0

    @get:Synchronized val current: Phase get() = phase

    /** A new attempt's number, or null while one is downloading or waiting for the installer's answer. */
    @Synchronized fun begin(): Int? {
        val t = now()
        if (phase == Phase.RUNNING && t - startedAt < runningStaleMs) return null
        if (phase == Phase.INSTALLING && t - startedAt < installingMs) return null
        phase = Phase.RUNNING
        startedAt = t
        return ++token
    }

    /** [attempt] committed its install session and now waits for the installer's answer. */
    @Synchronized fun installing(attempt: Int) {
        // the answer can come first (the dialog already up): then it stays in CONFIRM
        if (attempt == token && phase == Phase.RUNNING) { phase = Phase.INSTALLING; startedAt = now() }
    }

    /** The installer's dialog is up for [attempt]; false when a newer attempt owns the state. */
    @Synchronized fun confirming(attempt: Int): Boolean {
        if (attempt != token) return false
        phase = Phase.CONFIRM
        return true
    }

    /** Ends [attempt]; false (and nothing changes) when a newer attempt has started since. */
    @Synchronized fun end(attempt: Int): Boolean {
        if (attempt != token) return false
        phase = Phase.IDLE
        startedAt = 0L
        return true
    }

    /**
     * An installer answer for [attempt] is for the latest attempt. A process started again in between (Android can end
     * it while the installer works) has no attempt of its own yet and takes the answer's, so its confirmation still opens.
     */
    @Synchronized fun isCurrent(attempt: Int): Boolean {
        if (token == 0 && attempt > 0) token = attempt
        return attempt == token
    }

    /** The attempt whose installer dialog is up, if any. */
    @Synchronized fun confirmingAttempt(): Int? = if (phase == Phase.CONFIRM) token else null
}
