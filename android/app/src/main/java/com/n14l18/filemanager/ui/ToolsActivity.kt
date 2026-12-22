package com.n14l18.filemanager.ui

import android.content.Intent
import android.os.Bundle
import android.os.Environment
import android.view.View
import android.widget.Button
import android.widget.CheckBox
import android.widget.LinearLayout
import android.widget.ProgressBar
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.core.content.ContextCompat
import androidx.lifecycle.lifecycleScope
import com.google.android.material.appbar.MaterialToolbar
import com.n14l18.filemanager.N14L18App
import com.n14l18.filemanager.R
import com.n14l18.filemanager.core.ByteSizeFormatter
import com.n14l18.filemanager.core.DuplicateGroup
import com.n14l18.filemanager.core.FolderSizeNode
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File
import java.util.concurrent.atomic.AtomicBoolean

class ToolsActivity : AppCompatActivity() {

    private lateinit var app: N14L18App
    private lateinit var mode: String
    private lateinit var targetPath: String
    private lateinit var statusText: TextView
    private lateinit var container: LinearLayout
    private lateinit var scanBtn: Button
    private lateinit var cancelBtn: Button
    private lateinit var actionBtn: Button

    private var cancelFlag = AtomicBoolean(false)
    private var foundGroups: MutableList<DuplicateGroup> = mutableListOf()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        app = application as N14L18App
        setContentView(R.layout.activity_tools)

        mode = intent.getStringExtra("mode") ?: "size"
        targetPath = intent.getStringExtra("path")
            ?.takeIf { File(it).isDirectory }
            ?: Environment.getExternalStorageDirectory().absolutePath

        val toolbar = findViewById<MaterialToolbar>(R.id.toolbar)
        toolbar.title = if (mode == "duplicates") "Duplicate File Finder" else "Folder Size Analyser"
        toolbar.setNavigationOnClickListener { finish() }

        findViewById<TextView>(R.id.toolPathText).text = targetPath
        statusText = findViewById(R.id.toolStatusText)
        container = findViewById(R.id.toolResultsContainer)
        scanBtn = findViewById(R.id.btnToolScan)
        cancelBtn = findViewById(R.id.btnToolCancel)
        actionBtn = findViewById(R.id.btnToolAction)

        statusText.text = if (mode == "duplicates")
            "Scans by size + SHA-256 hash. Never deletes automatically."
        else
            "Scans selected folder on demand and lists largest subfolders/files first."

        scanBtn.setOnClickListener { startScan() }
        cancelBtn.setOnClickListener { cancelFlag.set(true) }
        actionBtn.setOnClickListener { moveSelectedDuplicatesToTrash() }
    }

    override fun onDestroy() {
        cancelFlag.set(true)
        super.onDestroy()
    }

    private fun startScan() {
        cancelFlag = AtomicBoolean(false)
        scanBtn.isEnabled = false
        cancelBtn.isEnabled = true
        actionBtn.visibility = View.GONE
        container.removeAllViews()
        statusText.text = "Scanning..."

        val dir = File(targetPath)
        lifecycleScope.launch(Dispatchers.IO) {
            if (mode == "duplicates") {
                val groups = app.duplicates.findDuplicates(
                    dir,
                    includeHidden = app.settings.showHiddenFiles,
                    followSymlinks = app.settings.followSymlinks,
                    cancelled = cancelFlag
                ) { msg -> runOnUiThread { statusText.text = msg } }

                withContext(Dispatchers.Main) {
                    scanBtn.isEnabled = true
                    cancelBtn.isEnabled = false
                    foundGroups = groups.toMutableList()
                    renderDuplicates()
                }
            } else {
                val root = app.folderSize.analyze(dir, cancelFlag) { msg ->
                    runOnUiThread { statusText.text = msg }
                }
                withContext(Dispatchers.Main) {
                    scanBtn.isEnabled = true
                    cancelBtn.isEnabled = false
                    renderSizeTree(root)
                }
            }
        }
    }

    private fun renderDuplicates() {
        container.removeAllViews()
        if (cancelFlag.get()) {
            statusText.text = "Scan cancelled."
            return
        }
        if (foundGroups.isEmpty()) {
            statusText.text = "No duplicate files found."
            return
        }
        statusText.text = "Found ${foundGroups.size} duplicate group(s). Check copies to move to Trash."
        actionBtn.visibility = View.VISIBLE

        for (group in foundGroups) {
            val card = LinearLayout(this).apply {
                orientation = LinearLayout.VERTICAL
                setBackgroundColor(ContextCompat.getColor(this@ToolsActivity, R.color.bg_surface))
                setPadding(28, 22, 28, 18)
                layoutParams = LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.MATCH_PARENT,
                    LinearLayout.LayoutParams.WRAP_CONTENT
                ).apply { bottomMargin = 16 }
            }
            card.addView(TextView(this).apply {
                text = "${group.files.size} identical • ${ByteSizeFormatter.format(group.size)} each • ${ByteSizeFormatter.format(group.wastedBytes)} recoverable"
                textSize = 13f
                setTextColor(ContextCompat.getColor(this@ToolsActivity, R.color.accent_default))
            })
            for (entry in group.files) {
                card.addView(CheckBox(this).apply {
                    text = "${entry.name}\n${entry.folderPath}"
                    textSize = 12f
                    isChecked = entry.selectedForRemoval
                    setTextColor(ContextCompat.getColor(this@ToolsActivity, R.color.text_primary))
                    setOnCheckedChangeListener { _, checked -> entry.selectedForRemoval = checked }
                })
            }
            container.addView(card)
        }
    }

    private fun moveSelectedDuplicatesToTrash() {
        val chosen = foundGroups.flatMap { it.files }.filter { it.selectedForRemoval }.map { File(it.path) }
        if (chosen.isEmpty()) {
            Toast.makeText(this, "Check at least one duplicate file first.", Toast.LENGTH_SHORT).show()
            return
        }
        AlertDialog.Builder(this)
            .setTitle("Move ${chosen.size} duplicate(s) to Trash?")
            .setMessage("Items will be moved to N14L18 Trash so you can restore them later.")
            .setPositiveButton("Move to Trash") { _, _ ->
                val res = app.trash.moveToTrash(chosen)
                Toast.makeText(this, res.summary, Toast.LENGTH_SHORT).show()
                val removed = chosen.map { it.absolutePath }.toSet()
                foundGroups.forEach { g -> g.files.removeAll { it.path in removed } }
                foundGroups.removeAll { it.files.size < 2 }
                renderDuplicates()
            }
            .setNegativeButton("Cancel", null)
            .show()
    }

    private fun renderSizeTree(root: FolderSizeNode) {
        container.removeAllViews()
        statusText.text = if (cancelFlag.get()) {
            "Cancelled — partial total ${ByteSizeFormatter.format(root.sizeBytes)}."
        } else {
            "Total: ${ByteSizeFormatter.formatExact(root.sizeBytes)} • ${root.fileCount} files, ${root.folderCount} folders"
        }

        if (root.children.isEmpty()) {
            container.addView(TextView(this).apply {
                text = "Folder is empty."
                setTextColor(ContextCompat.getColor(this@ToolsActivity, R.color.text_muted))
            })
            return
        }

        for (child in root.children) {
            val card = LinearLayout(this).apply {
                orientation = LinearLayout.VERTICAL
                setBackgroundColor(ContextCompat.getColor(this@ToolsActivity, R.color.bg_surface))
                setPadding(28, 20, 28, 20)
                layoutParams = LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.MATCH_PARENT,
                    LinearLayout.LayoutParams.WRAP_CONTENT
                ).apply { bottomMargin = 10 }
            }
            val top = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
            top.addView(TextView(this).apply {
                text = (if (child.isDirectory) "📁 " else "") + child.name
                textSize = 13.5f
                setTextColor(ContextCompat.getColor(this@ToolsActivity, R.color.text_primary))
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            })
            top.addView(TextView(this).apply {
                text = "${ByteSizeFormatter.format(child.sizeBytes)} (${String.format("%.1f%%", child.percentOfParent)})"
                textSize = 12f
                setTextColor(ContextCompat.getColor(this@ToolsActivity, R.color.text_secondary))
            })
            val bar = ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal).apply {
                max = 100
                progress = child.percentOfParent.toInt().coerceIn(0, 100)
                layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, 14).apply { topMargin = 10 }
            }
            card.addView(top)
            card.addView(bar)
            if (child.isDirectory) {
                card.setOnClickListener {
                    setResult(RESULT_OK, Intent().putExtra("navigatePath", child.path))
                    finish()
                }
            }
            container.addView(card)
        }
    }
}
