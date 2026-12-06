package net.oxog.phonebox.deskpanel

import android.view.KeyEvent
import android.view.Surface

/**
 * #1319: the page a volume key turns to, for the display's rotation. On the usual phone the keys are on the right edge,
 * with "+" nearer the top: in ROTATION_90 "+" ends up on the left, so it goes back a page, and in ROTATION_270 the
 * panel has turned over with the keys, "+" is on the right, and the two swap. Other keys aren't the panel's (null).
 */
object VolumeKeys {
    fun page(keyCode: Int, rotation: Int): String? {
        val turnedOver = rotation == Surface.ROTATION_270
        return when (keyCode) {
            KeyEvent.KEYCODE_VOLUME_UP -> if (turnedOver) "next" else "prev"
            KeyEvent.KEYCODE_VOLUME_DOWN -> if (turnedOver) "prev" else "next"
            else -> null
        }
    }
}
