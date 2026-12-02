package net.oxog.phonebox.deskpanel

import android.content.Context
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraManager
import android.os.Build
import androidx.annotation.RequiresApi

/**
 * The camera flash as the night screen's flashlight (#369). CameraManager.setTorchMode needs no CAMERA permission, so
 * the manifest stays without it; it exists from Android 6.0 (API 23), and below that the panel shows its white screen.
 */
class Torch(context: Context) {
    private val cameras = context.getSystemService(Context.CAMERA_SERVICE) as CameraManager?
    @Volatile private var lit: String? = null

    /** Lights or puts out the flash; false when the phone has none or another app holds the camera. */
    fun set(on: Boolean): Boolean {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.M) return false
        val manager = cameras ?: return false
        return try {
            if (on) {
                val id = lit ?: flashCamera(manager) ?: return false
                manager.setTorchMode(id, true)
                lit = id
            } else {
                lit?.let { manager.setTorchMode(it, false) }
                lit = null
            }
            true
        } catch (_: Exception) {
            if (!on) lit = null
            false
        }
    }

    /** The back camera when it has a flash (most phones have one only there), otherwise any camera that does. */
    @RequiresApi(Build.VERSION_CODES.M)
    private fun flashCamera(manager: CameraManager): String? = runCatching {
        manager.cameraIdList
            .map { it to manager.getCameraCharacteristics(it) }
            .filter { (_, c) -> c.get(CameraCharacteristics.FLASH_INFO_AVAILABLE) == true }
            .sortedBy { (_, c) -> if (c.get(CameraCharacteristics.LENS_FACING) == CameraCharacteristics.LENS_FACING_BACK) 0 else 1 }
            .firstOrNull()?.first
    }.getOrNull()
}
