package net.oxog.phonebox.deskpanel

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** #1063: a light sensor reports only on change, so the last reading held back must still reach the panel. */
class LightRelayTest {
    /** The reporter's trace: covering the sensor in a 10 lux room. */
    @Test
    fun theDarkAtTheEndOfAQuickDropIsSentOnceDue() {
        val relay = LightRelay()
        assertTrue(relay.offer(10f, 26_552))
        assertFalse(relay.offer(9f, 27_232))
        assertFalse(relay.offer(8f, 27_592))
        assertFalse(relay.offer(7f, 27_872))
        assertTrue(relay.offer(6f, 27_992))            // a noticeable change: sent
        for ((lux, at) in listOf(5f to 28_032L, 4f to 28_072L, 3f to 28_152L, 2f to 28_192L, 1f to 28_232L, 0f to 28_272L))
            assertFalse(relay.offer(lux, at))          // within 700 ms of it: held
        // the sensor now stays silent at 0 lux; the held reading is due 700 ms after the last one sent
        assertEquals(28_692L, relay.dueAt())
        assertNull(relay.flush(28_500))
        assertEquals(0f, relay.flush(28_692))
        assertNull(relay.dueAt())
    }

    @Test
    fun aSmallChangeIsSentAfterTheRefreshEvenWithoutAnotherReading() {
        val relay = LightRelay()
        assertTrue(relay.offer(4f, 0 + 100_000))
        assertFalse(relay.offer(2f, 1_000 + 100_000))   // 2 lux off: small, held
        assertEquals(110_000L, relay.dueAt())
        assertNull(relay.flush(109_999))
        assertEquals(2f, relay.flush(110_000))
    }

    @Test
    fun aLaterReadingReplacesTheHeldOneAndAReturnToTheSentValueNeedsNothing() {
        val relay = LightRelay()
        assertTrue(relay.offer(50f, 100_000))
        assertFalse(relay.offer(20f, 100_100))
        assertFalse(relay.offer(50f, 100_200))          // back where the panel already is
        assertNull(relay.dueAt())
        assertNull(relay.flush(200_000))
    }

    @Test
    fun aReadingOnTimeIsSentAtOnceAndClearsTheHeldOne() {
        val relay = LightRelay()
        assertTrue(relay.offer(100f, 100_000))
        assertFalse(relay.offer(10f, 100_300))
        assertTrue(relay.offer(0f, 100_800))
        assertNull(relay.dueAt())
    }
}
