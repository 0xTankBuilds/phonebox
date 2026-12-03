package net.oxog.phonebox.deskpanel

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class PhoneAppRulesTest {
    private val own = "net.oxog.phonebox.deskpanel"
    private val launcher = listOf(
        "org.mozilla.firefox" to "org.mozilla.fenix.HomeActivity",
        "com.example.mail" to "com.example.mail.Inbox",
        "com.example.mail" to "com.example.mail.Compose",
        own to "net.oxog.phonebox.deskpanel.MainActivity",
    )

    @Test
    fun aPackageInTheLauncherListStartsItsOwnLauncherActivity() {
        assertEquals("org.mozilla.fenix.HomeActivity", PhoneAppRules.launchActivity("org.mozilla.firefox", own, launcher))
        // several launcher entries: the first by name, the one the list shows
        assertEquals("com.example.mail.Compose", PhoneAppRules.launchActivity("com.example.mail", own, launcher))
    }

    @Test
    fun anythingElseStartsNothing() {
        assertNull(PhoneAppRules.launchActivity("com.example.unknown", own, launcher)) // installed or not, not a launcher app
        assertNull(PhoneAppRules.launchActivity(own, own, launcher)) // the panel itself
        for (bad in listOf("", "firefox", "org.mozilla.firefox/org.mozilla.fenix.HomeActivity", "org.mozilla.firefox/.HomeActivity",
                "intent:#Intent;component=org.mozilla.firefox/.X;end", "../org.mozilla.firefox", "org..firefox", "org.mozilla.firefox ",
                "org.mozilla.firefox\u0000"))
            assertNull(bad, PhoneAppRules.launchActivity(bad, own, launcher + (bad to "x.Y")))
    }

    @Test
    fun packageNamesAreDotSeparatedWordsOnly() {
        assertTrue(PhoneAppRules.isPackageName("com.example_app.v2"))
        for (bad in listOf("com", ".com.example", "com.example.", "com..example", "com/example", "com.example\\x", "com.ex ample",
                "com.exämple", "a.".repeat(200) + "b"))
            assertFalse(bad, PhoneAppRules.isPackageName(bad))
    }

    @Test
    fun theIconRouteNamesAPackageNeverAPath() {
        assertEquals("org.mozilla.firefox", PhoneAppRules.iconPackage("org.mozilla.firefox.png"))
        assertEquals("org.mozilla.firefox", PhoneAppRules.iconPackage("/org.mozilla.firefox.png"))
        for (bad in listOf("../versions.json", "../../shared_prefs/x.xml.png", "..%2F..%2Fx.png", "a/b.png", "x.png", ".png",
                "org.mozilla.firefox.png/", "versions.json", "org.mozilla.firefox.PNG", "org.mozilla.firefox.png.bak", "/../a.b.png"))
            assertNull(bad, PhoneAppRules.iconPackage(bad))
    }

    @Test
    fun onlyTheIconsOfListedAppsAndTheIndexStayInTheCache() {
        val files = listOf("versions.json", "org.mozilla.firefox.png", "com.removed.app.png", "org.mozilla.firefox.png.new",
            "com.example.mail.png.bak", "stray.txt", "com.example.mail.png")
        assertEquals(listOf("com.removed.app.png", "org.mozilla.firefox.png.new", "com.example.mail.png.bak", "stray.txt"),
            PhoneAppRules.staleIconFiles(files, setOf("org.mozilla.firefox", "com.example.mail"), "versions.json"))
    }
}
