package com.n14l18.filemanager.ui

import android.os.Build
import android.os.Bundle
import android.widget.TextView
import androidx.appcompat.app.AppCompatActivity
import com.google.android.material.appbar.MaterialToolbar
import com.n14l18.filemanager.N14L18App
import com.n14l18.filemanager.R
import com.n14l18.filemanager.core.AppBrand

class HelpAboutActivity : AppCompatActivity() {

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_help_about)

        val mode = intent.getStringExtra("mode") ?: "help"
        val toolbar = findViewById<MaterialToolbar>(R.id.toolbar)
        toolbar.setNavigationOnClickListener { finish() }
        val text = findViewById<TextView>(R.id.contentText)
        val app = application as N14L18App

        if (mode == "about") {
            toolbar.title = "About ${AppBrand.NAME}"
            text.text = """
                ${AppBrand.NAME} — ${AppBrand.DESCRIPTION}
                Version ${AppBrand.VERSION} (Android)

                Privacy & Offline Guarantee
                • 100% offline — does NOT even request the INTERNET permission.
                • No accounts, no cloud sync, no ads, no analytics, no telemetry.
                • All settings, bookmarks, thumbnails, and Trash stay locally in app storage.

                System Info
                • Android ${Build.VERSION.RELEASE} (API ${Build.VERSION.SDK_INT})
                • Device: ${Build.MANUFACTURER} ${Build.MODEL}
                • Data dir: ${app.filesDir.absolutePath}

                Built with Kotlin, AndroidX, and Material 3 (Apache 2.0).
            """.trimIndent()
        } else {
            toolbar.title = "Help & Quick Guide"
            text.text = """
                Basic Navigation
                • Tap a folder to open it; tap a file to preview safely or open with another app.
                • Tap the + button in the tab bar to open multiple independent tabs.
                • Tap breadcrumbs or the pencil icon to jump directly to any path.
                • Swipe down to refresh the current folder.

                Multi-Select & Operations
                • Long-press any file or folder to start multi-select.
                • Use the bottom bar to Copy, Cut/Move, Rename (or Batch Rename when 2+ items are selected), Share, Compress to ZIP, or Delete to Trash.
                • After Copy/Cut, navigate to any folder or tab and tap Paste Here.

                Safety & Trash
                • Normal delete moves items into N14L18 Trash so you can Restore them.
                • Overwriting existing files always prompts Replace / Keep Both / Skip / Cancel.
                • ZIP extraction enforces Zip Slip path-traversal protection.

                Advanced Tools
                • Duplicate File Finder: confirms exact duplicates using SHA-256 (never auto-deletes).
                • Folder Size Analyser: scans on demand and sorts largest items first.
                • Offline Search: supports extension, hidden files, files-only, and plain-text content search.
            """.trimIndent()
        }
    }
}
