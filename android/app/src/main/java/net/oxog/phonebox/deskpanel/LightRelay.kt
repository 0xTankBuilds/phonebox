package net.oxog.phonebox.deskpanel

import kotlin.math.abs

/**
 * Decides which room-light readings reach the panel: a noticeable change at most every [minGapMs], a small one at most
 * every [refreshMs]. A light sensor reports only on change, so a reading held back here may be the last one for a
 * long time (a dark room sits at 0 lux and sends nothing more): the latest held-back reading is kept and sent once it
 * is due (#1063).
 */
class LightRelay(private val minGapMs: Long = 700, private val refreshMs: Long = 10_000) {
    private var sent = -1f
    private var sentAt = 0L
    private var pending: Float? = null

    private fun noticeable(lux: Float) = sent < 0 || abs(lux - sent) > maxOf(3f, sent * 0.15f)

    /** A new reading at [now]: true when it is to be sent now; otherwise it is held, and [dueAt] says until when. */
    @Synchronized
    fun offer(lux: Float, now: Long): Boolean {
        val wait = if (noticeable(lux)) minGapMs else refreshMs
        if (sent >= 0 && now - sentAt < wait) {
            pending = lux
            return false
        }
        sent = lux
        sentAt = now
        pending = null
        return true
    }

    /** When the held-back reading is due, or null when none is held (or it equals what the panel has). */
    @Synchronized
    fun dueAt(): Long? {
        val p = pending ?: return null
        if (p == sent) return null
        return sentAt + if (noticeable(p)) minGapMs else refreshMs
    }

    /** The held-back reading when it is due at [now], counted as sent; null when there is none or it isn't due yet. */
    @Synchronized
    fun flush(now: Long): Float? {
        val at = dueAt() ?: run { pending = null; return null }
        if (now < at) return null
        val p = pending ?: return null
        sent = p
        sentAt = now
        pending = null
        return p
    }
}
