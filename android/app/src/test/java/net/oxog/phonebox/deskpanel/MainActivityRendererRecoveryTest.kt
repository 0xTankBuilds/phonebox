package net.oxog.phonebox.deskpanel

import android.view.ViewGroup
import android.webkit.RenderProcessGoneDetail
import android.webkit.WebView
import org.junit.Assert.assertNotSame
import org.junit.Assert.assertSame
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config

/** A dead WebView renderer must not take the panel down with it (#1335): the view is replaced and the panel reloads. */
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class MainActivityRendererRecoveryTest {
    private class GoneDetail : RenderProcessGoneDetail() {
        override fun didCrash(): Boolean = true
        override fun rendererPriorityAtExit(): Int = 0
    }

    @Test
    fun aGoneRendererIsReplacedWithAFreshPanelWebView() {
        val controller = Robolectric.buildActivity(MainActivity::class.java).create()
        val activity = controller.get()
        try {
            val content = activity.findViewById<ViewGroup>(android.R.id.content)
            val first = content.getChildAt(0) as WebView
            val client = first.webViewClient
            assertTrue("the client must report the loss as handled", client.onRenderProcessGone(first, GoneDetail()))
            val second = content.getChildAt(0) as WebView
            assertNotSame("a fresh WebView replaces the dead one", first, second)
            // a late callback from the dead view must not replace the rebuilt panel again
            assertTrue(client.onRenderProcessGone(first, GoneDetail()))
            assertSame("the rebuilt panel stays", second, content.getChildAt(0))
        } finally {
            controller.destroy()
        }
    }
}
