package com.n14l18.filemanager.ui

import android.os.Bundle
import android.view.Gravity
import android.widget.Button
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.core.content.ContextCompat
import com.google.android.material.appbar.MaterialToolbar
import com.n14l18.filemanager.N14L18App
import com.n14l18.filemanager.R
import com.n14l18.filemanager.core.ByteSizeFormatter
import com.n14l18.filemanager.core.FileEntry

class TrashActivity : AppCompatActivity() {

    private lateinit var app: N14L18App
    private lateinit var container: LinearLayout
    private lateinit var summary: TextView

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        app = application as N14L18App
        setContentView(R.layout.activity_trash)

        findViewById<MaterialToolbar>(R.id.toolbar).setNavigationOnClickListener { finish() }
        container = findViewById(R.id.trashContainer)
        summary = findViewById(R.id.trashSummary)

        findViewById<Button>(R.id.btnEmptyTrash).setOnClickListener {
            if (app.trash.list().isEmpty()) return@setOnClickListener
            AlertDialog.Builder(this)
                .setTitle("Empty Trash?")
                .setMessage("Permanently delete all items in N14L18 Trash? This cannot be undone.")
                .setPositiveButton("Empty Trash") { _, _ ->
                    val res = app.trash.emptyTrash()
                    Toast.makeText(this, res.summary, Toast.LENGTH_SHORT).show()
                    reload()
                }
                .setNegativeButton("Cancel", null)
                .show()
        }

        reload()
    }

    private fun reload() {
        container.removeAllViews()
        val entries = app.trash.list()
        val total = entries.sumOf { it.size }
        summary.text = "${entries.size} item(s) • ${ByteSizeFormatter.format(total)}"

        if (entries.isEmpty()) {
            container.addView(TextView(this).apply {
                text = "N14L18 Trash is empty."
                gravity = Gravity.CENTER
                setPadding(24, 96, 24, 24)
                setTextColor(ContextCompat.getColor(this@TrashActivity, R.color.text_muted))
            })
            return
        }

        for (entry in entries) {
            val card = LinearLayout(this).apply {
                orientation = LinearLayout.VERTICAL
                setBackgroundColor(ContextCompat.getColor(this@TrashActivity, R.color.bg_surface))
                setPadding(36, 28, 36, 20)
                layoutParams = LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.MATCH_PARENT,
                    LinearLayout.LayoutParams.WRAP_CONTENT
                ).apply { bottomMargin = 16 }
            }
            card.addView(TextView(this).apply {
                text = entry.name
                textSize = 15f
                setTextColor(ContextCompat.getColor(this@TrashActivity, R.color.text_primary))
            })
            card.addView(TextView(this).apply {
                text = "${ByteSizeFormatter.format(entry.size)} • ${FileEntry.formatDate(entry.deletedAt)}\nOriginal: ${entry.originalPath}"
                textSize = 12f
                setTextColor(ContextCompat.getColor(this@TrashActivity, R.color.text_secondary))
            })
            val row = LinearLayout(this).apply {
                orientation = LinearLayout.HORIZONTAL
                gravity = Gravity.END
            }
            row.addView(Button(this, null, android.R.attr.borderlessButtonStyle).apply {
                text = "Restore"
                setTextColor(ContextCompat.getColor(this@TrashActivity, R.color.accent_default))
                setOnClickListener {
                    val res = app.trash.restore(entry)
                    Toast.makeText(this@TrashActivity, res.summary, Toast.LENGTH_SHORT).show()
                    reload()
                }
            })
            row.addView(Button(this, null, android.R.attr.borderlessButtonStyle).apply {
                text = "Delete"
                setTextColor(ContextCompat.getColor(this@TrashActivity, R.color.danger))
                setOnClickListener {
                    AlertDialog.Builder(this@TrashActivity)
                        .setTitle("Delete permanently?")
                        .setMessage("Remove \"${entry.name}\" forever?")
                        .setPositiveButton("Delete") { _, _ ->
                            app.trash.deletePermanently(entry)
                            reload()
                        }
                        .setNegativeButton("Cancel", null)
                        .show()
                }
            })
            card.addView(row)
            container.addView(card)
        }
    }
}
