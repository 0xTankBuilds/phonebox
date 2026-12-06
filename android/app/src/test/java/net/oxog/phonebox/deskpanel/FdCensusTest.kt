package net.oxog.phonebox.deskpanel

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.nio.file.Files

/** #1035: the descriptor census names kinds and counts, never a path, and logs only as the count climbs. */
class FdCensusTest {
    @Test
    fun eachLinkTargetGetsItsKind() {
        assertEquals("socket", FdCensus.kindOf("socket:[123456]"))
        assertEquals("pipe", FdCensus.kindOf("pipe:[42]"))
        assertEquals("eventfd", FdCensus.kindOf("anon_inode:[eventfd]"))
        assertEquals("epoll", FdCensus.kindOf("anon_inode:[eventpoll]"))
        assertEquals("sync", FdCensus.kindOf("anon_inode:sync_file"))
        assertEquals("dmabuf", FdCensus.kindOf("anon_inode:dmabuf"))
        assertEquals("dmabuf", FdCensus.kindOf("/dmabuf:"))
        assertEquals("anon", FdCensus.kindOf("anon_inode:[timerfd]"))
        assertEquals("memory", FdCensus.kindOf("/dev/ashmem"))
        assertEquals("memory", FdCensus.kindOf("/memfd:jit-cache (deleted)"))
        assertEquals("device", FdCensus.kindOf("/dev/binder"))
        assertEquals("file", FdCensus.kindOf("/data/user/0/net.oxog.phonebox.deskpanel/shared_prefs/panel-ui.xml"))
    }

    @Test
    fun theSummaryHasNoPathOnlyKindsMostFirst() {
        val dir = Files.createTempDirectory("fd").toFile()
        try {
            val targets = listOf("socket:[1]", "socket:[2]", "socket:[3]", "pipe:[4]", "/data/user/0/secret-name.db", "anon_inode:[eventfd]")
            targets.forEachIndexed { i, _ -> File(dir, i.toString()).createNewFile() }
            File(dir, "99").createNewFile() // its link can't be read: still counted, so the total isn't short
            val counts = FdCensus.take(dir) { path ->
                targets.getOrNull(File(path).name.toInt()) ?: throw java.io.IOException("gone")
            }
            assertEquals(mapOf("socket" to 3, "pipe" to 1, "file" to 1, "eventfd" to 1, "unknown" to 1), counts)
            val line = FdCensus.summary(counts)
            assertEquals("7 (socket 3, eventfd 1, file 1, pipe 1, unknown 1)", line)
            assertFalse(line.contains("secret"))
        } finally {
            dir.deleteRecursively()
        }
    }

    @Test
    fun aMissingFolderCountsNothing() {
        assertTrue(FdCensus.take(File("/no/such/folder/fd")) { it }.isEmpty())
    }

    @Test
    fun theWatchLogsAtTheFirstMarkAndThenEveryStep() {
        val watch = FdCensus.Watch()
        fun at(n: Int) = watch.check(mapOf("socket" to n))
        assertNull(at(999))
        assertEquals("1000 (socket 1000)", at(1000))
        assertNull(at(1200))           // the same mark is not logged twice
        assertNull(at(1499))
        assertEquals("1700 (socket 1700)", at(1700))
        assertNull(at(1999))           // the next mark is 2000, not 1700 + 500
        assertEquals("3100 (socket 3100)", at(3100)) // a jump past several marks logs once
        assertNull(at(3400))
        assertEquals("3500 (socket 3500)", at(3500))
    }

    @Test
    fun thePanelStreamBacksOffToThirtySecondsWhileItFails() {
        val max = MainActivity.PANEL_STREAM_RETRY_MAX_MS
        val waits = (0..6).map { AgentStream.retryWait(false, null, it, 2000, max, 2000) }
        assertEquals(listOf(2000L, 4000L, 8000L, 16000L, 30000L, 30000L, 30000L), waits)
        assertEquals(300L, AgentStream.retryWait(true, null, 5, 2000, max, 2000))   // after a connection that opened
        assertEquals(2000L, AgentStream.retryWait(false, 403, 5, 2000, max, 2000))  // the bridge switch is off
        // the defaults keep a fixed 2 s for the other streams
        assertEquals(2000L, AgentStream.retryWait(false, null, 6, 2000, 2000, 2000))
    }

    @Test
    fun beforeAndroid10TheWatchLogsEarlierAndCloser() {
        // #1291: Android 8 and 9 stop near 1024 descriptors, so the climb shows from 400 in steps of 100
        val old = FdCensus.Watch.forSdk(26)
        assertNull(old.check(mapOf("socket" to 399)))
        assertEquals("400 (socket 400)", old.check(mapOf("socket" to 400)))
        assertNull(old.check(mapOf("socket" to 499)))
        assertEquals("500 (socket 500)", old.check(mapOf("socket" to 500)))
        // Android 10 and later keep the old marks
        val new = FdCensus.Watch.forSdk(29)
        assertNull(new.check(mapOf("socket" to 999)))
        assertEquals("1000 (socket 1000)", new.check(mapOf("socket" to 1000)))
    }
}
