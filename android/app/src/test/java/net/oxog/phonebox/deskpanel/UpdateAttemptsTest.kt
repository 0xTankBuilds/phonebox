package net.oxog.phonebox.deskpanel

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Assert.fail
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.InputStream
import java.net.ServerSocket
import java.net.Socket
import java.net.SocketException
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit

/** The app's own update over the paired link (#1274): which attempt owns the state, and how a download ends. */
class UpdateAttemptsTest {

    private var clock = 1_000_000L
    private fun attempts() = UpdateAttempts(runningStaleMs = 420_000, installingMs = 180_000) { clock }

    @Test
    fun aSlowDownloadKeepsItsGuardUntilItEnds() {
        val a = attempts()
        val first = a.begin()!!
        // well past the old 3-minute expiry, while the download still trickles in: a second tap starts nothing
        clock += 300_000
        assertNull(a.begin())
        // the attempt ends (done or failed): the next tap starts one
        assertTrue(a.end(first))
        assertNotNull(a.begin())
    }

    @Test
    fun aRunningAttemptWhoseWorkerNeverRanExpiresOnlyAsASafety() {
        val a = attempts()
        a.begin()!!
        clock += 419_999
        assertNull(a.begin())
        clock += 1
        assertNotNull(a.begin())
    }

    @Test
    fun aCommittedSessionWaitsForTheInstallerWithATimeSafety() {
        val a = attempts()
        val first = a.begin()!!
        a.installing(first)
        assertEquals(UpdateAttempts.Phase.INSTALLING, a.current)
        clock += 179_999
        assertNull(a.begin())
        clock += 1                                              // the installer's answer was lost
        assertNotNull(a.begin())
    }

    @Test
    fun anEarlierSessionsAnswerLeavesANewerAttemptAlone() {
        val a = attempts()
        val first = a.begin()!!
        a.installing(first)
        assertTrue(a.isCurrent(first))
        assertTrue(a.confirming(first))
        // a tap while the dialog is up starts over
        val second = a.begin()!!
        assertEquals(UpdateAttempts.Phase.RUNNING, a.current)
        // ... and the first session's late STATUS_FAILURE_ABORTED is ignored: the new download keeps its guard
        assertFalse(a.isCurrent(first))
        assertFalse(a.end(first))
        assertFalse(a.confirming(first))
        assertEquals(UpdateAttempts.Phase.RUNNING, a.current)
        assertNull(a.begin())
        // the first attempt's worker finishing late changes nothing either
        a.installing(first)
        assertEquals(UpdateAttempts.Phase.RUNNING, a.current)
        assertTrue(a.end(second))
        assertEquals(UpdateAttempts.Phase.IDLE, a.current)
    }

    @Test
    fun theConfirmationCanArriveBeforeTheWorkerMarksTheSessionCommitted() {
        val a = attempts()
        val first = a.begin()!!
        assertTrue(a.confirming(first))
        a.installing(first)
        assertEquals(UpdateAttempts.Phase.CONFIRM, a.current)
        assertEquals(first, a.confirmingAttempt())
    }

    @Test
    fun aProcessStartedAgainTakesTheInstallersAnswer() {
        val a = attempts()                                      // fresh process: no attempt of its own
        assertTrue(a.isCurrent(3))
        assertTrue(a.confirming(3))
        assertEquals(3, a.confirmingAttempt())
        assertEquals(4, a.begin())
        assertFalse(a.isCurrent(3))
    }

    @Test
    fun theBodyIsCopiedWhole() {
        val out = ByteArrayOutputStream()
        assertTrue(copyApkBody(ByteArrayInputStream(ByteArray(200_000) { it.toByte() }), out, 1_000_000, Long.MAX_VALUE) { false })
        assertEquals(200_000, out.size())
    }

    @Test
    fun aBodyThatKeepsTricklingInIsCutAtTheDeadline() {
        // one byte per read, each well inside the per-read timeout, ten seconds apart
        var now = 0L
        val trickle = object : InputStream() {
            override fun read(): Int = throw UnsupportedOperationException()
            override fun read(b: ByteArray, off: Int, len: Int): Int { now += 10_000; b[off] = 1; return 1 }
        }
        assertFalse(copyApkBody(trickle, ByteArrayOutputStream(), 1_000_000, deadline = 300_000, now = { now }) { false })
        assertTrue(now in 300_000..310_000)
    }

    @Test
    fun aBodyTooLargeOrAStopEndsTheCopy() {
        assertFalse(copyApkBody(ByteArrayInputStream(ByteArray(2_000)), ByteArrayOutputStream(), 1_000, Long.MAX_VALUE) { false })
        assertFalse(copyApkBody(ByteArrayInputStream(ByteArray(2_000)), ByteArrayOutputStream(), 1_000_000, Long.MAX_VALUE) { true })
    }

    @Test
    fun closingTheStreamEndsAReadBlockedOnIt() {
        // what close() relies on: a socket's stream closed from another thread makes the blocked read throw at once
        ServerSocket(0).use { server ->
            Socket("127.0.0.1", server.localPort).use { client ->
                server.accept().use { _ ->                      // connected, and never sends anything
                    val body = client.getInputStream()
                    val ended = CountDownLatch(1)
                    var error: Throwable? = null
                    val reader = Thread {
                        try { copyApkBody(body, ByteArrayOutputStream(), 1_000_000, Long.MAX_VALUE) { false } }
                        catch (e: Throwable) { error = e }
                        ended.countDown()
                    }.apply { start() }
                    Thread.sleep(200)
                    assertEquals(1L, ended.count)                // blocked on the read
                    body.close()
                    if (!ended.await(5, TimeUnit.SECONDS)) fail("the read kept going after the stream was closed")
                    reader.join()
                    assertTrue(error is SocketException)
                }
            }
        }
    }
}
