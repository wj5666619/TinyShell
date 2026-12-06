package com.wj5666619.tinyshell

import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith

@RunWith(AndroidJUnit4::class)
class UpdateDownloadTest {

    @Test
    fun downloadFallsBackToSecondSourceAndVerifiesHash() {
        val context = InstrumentationRegistry.getInstrumentation().targetContext
        val apk = "https://cdn.jsdelivr.net/gh/wj5666619/TinyShell@main/docs/downloads/TinyShell-0.6.6.apk"
        val info = UpdateInfo(
            version = "0.6.6",
            url = "https://127.0.0.1:9/TinyShell-0.6.6.apk",
            sha256 = "06cd932da2c9113b4058fbd61c63edaf8bdf54d9714055e39c04c0f53e0bf570",
            size = 2724716L,
            notes = "instrumentation download test",
            downloadUrls = listOf(
                "https://127.0.0.1:9/TinyShell-0.6.6.apk",
                apk
            )
        )

        val file = UpdateManager(context).download(info)

        assertTrue(file.exists())
        assertEquals(info.size, file.length())
    }
}
