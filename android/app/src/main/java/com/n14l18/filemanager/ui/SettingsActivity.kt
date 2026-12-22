package com.n14l18.filemanager.ui

import android.os.Bundle
import android.widget.Button
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.appcompat.widget.SwitchCompat
import androidx.core.content.ContextCompat
import com.google.android.material.appbar.MaterialToolbar
import com.n14l18.filemanager.N14L18App
import com.n14l18.filemanager.R
import com.n14l18.filemanager.core.*

class SettingsActivity : AppCompatActivity() {

    private lateinit var app: N14L18App
    private lateinit var container: LinearLayout

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        app = application as N14L18App
        setContentView(R.layout.activity_settings)

        findViewById<MaterialToolbar>(R.id.toolbar).setNavigationOnClickListener { finish() }
        container = findViewById(R.id.settingsContainer)
        rebuild()
    }

    private fun rebuild() {
        container.removeAllViews()
        val s = app.settings

        addHeader("Appearance")
        addPickerRow("Theme", s.themeMode.name) {
            val options = ThemeMode.entries.toTypedArray()
            AlertDialog.Builder(this)
                .setTitle("Theme")
                .setItems(options.map { it.name.lowercase().replaceFirstChar(Char::uppercase) }.toTypedArray()) { _, which ->
                    s.themeMode = options[which]
                    save()
                    app.applyThemeMode(s.themeMode)
                    recreate()
                }.show()
        }
        addPickerRow("Accent Colour", s.accentName) {
            val names = AppBrand.ACCENT_PRESETS.map { it.name }.toTypedArray()
            AlertDialog.Builder(this)
                .setTitle("Accent Colour")
                .setItems(names) { _, which ->
                    s.accentName = names[which]
                    save()
                    rebuild()
                }.show()
        }

        addHeader("File Display")
        addPickerRow("Default View", s.viewMode.name) {
            val options = ViewMode.entries.toTypedArray()
            AlertDialog.Builder(this)
                .setTitle("Default View")
                .setItems(options.map { it.name }.toTypedArray()) { _, which ->
                    s.viewMode = options[which]; save(); rebuild()
                }.show()
        }
        addSwitch("Folders first", s.foldersFirst) { s.foldersFirst = it; save() }
        addSwitch("Show file extensions", s.showFileExtensions) { s.showFileExtensions = it; save() }
        addSwitch("Show hidden files (dotfiles)", s.showHiddenFiles) { s.showHiddenFiles = it; save() }

        addHeader("Safety & Operations")
        addSwitch("Confirm before moving to Trash", s.confirmTrashDelete) { s.confirmTrashDelete = it; save() }
        addSwitch("Confirm before permanent delete", s.confirmPermanentDelete) { s.confirmPermanentDelete = it; save() }
        addSwitch("Follow symlinks in recursive ops", s.followSymlinks) { s.followSymlinks = it; save() }
        addSwitch("Track recent folders locally", s.trackRecentFolders) { s.trackRecentFolders = it; save() }

        addHeader("Cache & Privacy")
        addActionButton("Clear Thumbnail Cache (${ByteSizeFormatter.format(app.thumbnailCacheSizeBytes())})") {
            app.clearThumbnailCache()
            Toast.makeText(this, "Thumbnail cache cleared.", Toast.LENGTH_SHORT).show()
            rebuild()
        }
        addActionButton("Clear Recent Folders History") {
            app.recent.clear()
            Toast.makeText(this, "Recent folders cleared.", Toast.LENGTH_SHORT).show()
        }
        addActionButton("Clear Application Logs") {
            app.logger.clear()
            Toast.makeText(this, "Application logs cleared.", Toast.LENGTH_SHORT).show()
        }
        addActionButton("Reset Settings to Defaults") {
            AlertDialog.Builder(this)
                .setTitle("Reset settings?")
                .setMessage("Restore default N14L18 settings? Files and bookmarks are untouched.")
                .setPositiveButton("Reset") { _, _ ->
                    app.settings = AppSettings()
                    save()
                    app.applyThemeMode(app.settings.themeMode)
                    recreate()
                }
                .setNegativeButton("Cancel", null)
                .show()
        }

        container.addView(TextView(this).apply {
            text = "\nN14L18 works 100% offline. Zero telemetry, zero analytics, zero INTERNET permission."
            textSize = 12f
            setTextColor(ContextCompat.getColor(this@SettingsActivity, R.color.text_muted))
            setPadding(8, 24, 8, 24)
        })
    }

    private fun save() = app.settingsStore.save(app.settings)

    private fun addHeader(title: String) {
        container.addView(TextView(this).apply {
            text = title
            textSize = 13f
            setTextColor(ContextCompat.getColor(this@SettingsActivity, R.color.accent_default))
            setPadding(4, 28, 4, 8)
        })
    }

    private fun addPickerRow(label: String, value: String, onClick: () -> Unit) {
        val row = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            setBackgroundColor(ContextCompat.getColor(this@SettingsActivity, R.color.bg_surface))
            setPadding(32, 28, 32, 28)
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = 6 }
            setOnClickListener { onClick() }
        }
        row.addView(TextView(this).apply {
            text = label
            textSize = 14.5f
            setTextColor(ContextCompat.getColor(this@SettingsActivity, R.color.text_primary))
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        })
        row.addView(TextView(this).apply {
            text = value
            textSize = 13.5f
            setTextColor(ContextCompat.getColor(this@SettingsActivity, R.color.text_secondary))
        })
        container.addView(row)
    }

    private fun addSwitch(label: String, initial: Boolean, onChange: (Boolean) -> Unit) {
        val sw = SwitchCompat(this).apply {
            text = label
            isChecked = initial
            textSize = 14.5f
            setTextColor(ContextCompat.getColor(this@SettingsActivity, R.color.text_primary))
            setBackgroundColor(ContextCompat.getColor(this@SettingsActivity, R.color.bg_surface))
            setPadding(32, 20, 32, 20)
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = 6 }
            setOnCheckedChangeListener { _, checked -> onChange(checked) }
        }
        container.addView(sw)
    }

    private fun addActionButton(label: String, onClick: () -> Unit) {
        container.addView(Button(this).apply {
            text = label
            isAllCaps = false
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = 8 }
            setOnClickListener { onClick() }
        })
    }
}
