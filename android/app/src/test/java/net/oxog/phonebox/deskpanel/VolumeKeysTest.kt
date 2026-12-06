package net.oxog.phonebox.deskpanel

import android.view.KeyEvent
import android.view.Surface
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

/** #1319: the volume key that is on the left (or on top) goes back a page, whichever way up the panel is. */
class VolumeKeysTest {
    private val up = KeyEvent.KEYCODE_VOLUME_UP
    private val down = KeyEvent.KEYCODE_VOLUME_DOWN

    @Test
    fun portraitKeepsUpForThePreviousPage() {
        assertEquals("prev", VolumeKeys.page(up, Surface.ROTATION_0))
        assertEquals("next", VolumeKeys.page(down, Surface.ROTATION_0))
    }

    @Test
    fun landscapeWithPlusOnTheLeftKeepsUpForThePreviousPage() {
        assertEquals("prev", VolumeKeys.page(up, Surface.ROTATION_90))
        assertEquals("next", VolumeKeys.page(down, Surface.ROTATION_90))
    }

    @Test
    fun upsideDownPortraitKeepsTheMapping() {
        assertEquals("prev", VolumeKeys.page(up, Surface.ROTATION_180))
        assertEquals("next", VolumeKeys.page(down, Surface.ROTATION_180))
    }

    @Test
    fun landscapeTurnedOverSwapsTheKeys() {
        assertEquals("next", VolumeKeys.page(up, Surface.ROTATION_270))
        assertEquals("prev", VolumeKeys.page(down, Surface.ROTATION_270))
    }

    @Test
    fun otherKeysAreNotThePanels() {
        for (rotation in listOf(Surface.ROTATION_0, Surface.ROTATION_90, Surface.ROTATION_180, Surface.ROTATION_270)) {
            assertNull(VolumeKeys.page(KeyEvent.KEYCODE_VOLUME_MUTE, rotation))
            assertNull(VolumeKeys.page(KeyEvent.KEYCODE_BACK, rotation))
        }
    }
}
