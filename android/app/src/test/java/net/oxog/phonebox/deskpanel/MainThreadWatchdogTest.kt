package net.oxog.phonebox.deskpanel

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

/** #1291: a main thread that stops running its beats is reported once per stall, and again after it recovered. */
class MainThreadWatchdogTest {
    private var clock = 0L
    private val pending = ArrayList<Runnable>()
    private val reports = ArrayList<Long>()
    private val dog = MainThreadWatchdog(now = { clock }, post = { pending.add(it) }, report = { reports.add(it) }, stallMs = 20_000)

    private fun mainThreadRuns() { val run = pending.toList(); pending.clear(); run.forEach { it.run() } }

    @Test
    fun aMainThreadThatAnswersIsNeverReported() {
        repeat(20) { clock += 5_000; dog.tick(); mainThreadRuns() }
        assertTrue(reports.isEmpty())
    }

    @Test
    fun aBlockedMainThreadIsReportedOnceAfterTheStall() {
        dog.tick(); mainThreadRuns()
        // from here the main thread runs nothing
        repeat(3) { clock += 5_000; dog.tick() }
        assertTrue(reports.isEmpty()) // 15 s: not yet
        clock += 5_000; dog.tick()
        assertEquals(listOf(20_000L), reports)
        repeat(10) { clock += 5_000; dog.tick() }
        assertEquals(1, reports.size) // one report per stall, not one per tick
    }

    @Test
    fun aStallAfterRecoveringIsReportedAgain() {
        repeat(5) { clock += 5_000; dog.tick() }
        assertEquals(1, reports.size)
        mainThreadRuns() // the beats get through: the stall is over
        repeat(5) { clock += 5_000; dog.tick() }
        assertEquals(2, reports.size)
    }

    @Test
    fun theStackNamesTheThreadAndItsFrames() {
        val text = MainThreadWatchdog.stack(Thread.currentThread(), max = 3)
        assertTrue(text.startsWith(Thread.currentThread().name))
        assertTrue(text.lines().drop(1).take(3).all { it.startsWith("    at ") })
    }
}
