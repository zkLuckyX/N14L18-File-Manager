package com.n14l18.filemanager.ui

import android.app.Activity
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.webkit.MimeTypeMap
import android.widget.CheckBox
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AlertDialog
import androidx.core.content.FileProvider
import com.n14l18.filemanager.N14L18App
import com.n14l18.filemanager.core.*
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File
import java.util.Locale
import java.util.concurrent.CountDownLatch
import java.util.concurrent.atomic.AtomicBoolean

object AndroidHelpers {

    fun openExternally(context: Context, file: File) {
        try {
            val uri: Uri = FileProvider.getUriForFile(context, "${context.packageName}.fileprovider", file)
            val mime = guessMime(file)
            val intent = Intent(Intent.ACTION_VIEW).apply {
                setDataAndType(uri, mime)
                addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            }
            context.startActivity(Intent.createChooser(intent, "Open ${file.name}"))
        } catch (e: Exception) {
            Toast.makeText(context, "No app available to open this file: ${e.message}", Toast.LENGTH_LONG).show()
        }
    }

    fun shareFiles(context: Context, files: List<File>) {
        val valid = files.filter { it.isFile }
        if (valid.isEmpty()) {
            Toast.makeText(context, "Select one or more files to share.", Toast.LENGTH_SHORT).show()
            return
        }
        try {
            val intent = if (valid.size == 1) {
                val uri = FileProvider.getUriForFile(context, "${context.packageName}.fileprovider", valid.first())
                Intent(Intent.ACTION_SEND).apply {
                    type = guessMime(valid.first())
                    putExtra(Intent.EXTRA_STREAM, uri)
                    addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
                }
            } else {
                val uris = ArrayList<Uri>(valid.map {
                    FileProvider.getUriForFile(context, "${context.packageName}.fileprovider", it)
                })
                Intent(Intent.ACTION_SEND_MULTIPLE).apply {
                    type = "*/*"
                    putParcelableArrayListExtra(Intent.EXTRA_STREAM, uris)
                    addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
                }
            }
            context.startActivity(Intent.createChooser(intent, "Share via"))
        } catch (e: Exception) {
            Toast.makeText(context, "Could not share: ${e.message}", Toast.LENGTH_LONG).show()
        }
    }

    fun copyText(context: Context, label: String, text: String) {
        val cm = context.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
        cm.setPrimaryClip(ClipData.newPlainText(label, text))
        Toast.makeText(context, "Copied to clipboard", Toast.LENGTH_SHORT).show()
    }

    fun guessMime(file: File): String {
        val ext = file.name.substringAfterLast('.', "").lowercase(Locale.ROOT)
        return MimeTypeMap.getSingleton().getMimeTypeFromExtension(ext) ?: "*/*"
    }

    fun promptConflictSync(activity: Activity, req: ConflictRequest): ConflictResponse {
        val latch = CountDownLatch(1)
        var result = ConflictResponse(ConflictChoice.CANCEL, false)
        activity.runOnUiThread {
            if (activity.isFinishing || activity.isDestroyed) {
                latch.countDown()
                return@runOnUiThread
            }
            val name = File(req.destPath).name
            val layout = LinearLayout(activity).apply {
                orientation = LinearLayout.VERTICAL
                setPadding(56, 28, 56, 12)
            }
            val details = TextView(activity).apply {
                text = "Incoming: ${ByteSizeFormatter.format(req.sourceSize)} (${FileEntry.formatDate(req.sourceModified)})\n" +
                    "Existing: ${ByteSizeFormatter.format(req.destSize)} (${FileEntry.formatDate(req.destModified)})\n\n" +
                    "Destination: ${req.destPath}"
                textSize = 13f
            }
            val applyAll = CheckBox(activity).apply { text = "Apply to all remaining conflicts" }
            layout.addView(details)
            layout.addView(applyAll)

            AlertDialog.Builder(activity)
                .setTitle("Conflict: \"$name\" already exists")
                .setView(layout)
                .setPositiveButton("Replace") { _, _ -> result = ConflictResponse(ConflictChoice.REPLACE, applyAll.isChecked); latch.countDown() }
                .setNeutralButton("Keep Both") { _, _ -> result = ConflictResponse(ConflictChoice.KEEP_BOTH, applyAll.isChecked); latch.countDown() }
                .setNegativeButton("Skip") { _, _ -> result = ConflictResponse(ConflictChoice.SKIP, applyAll.isChecked); latch.countDown() }
                .setOnCancelListener { result = ConflictResponse(ConflictChoice.CANCEL, false); latch.countDown() }
                .show()
        }
        latch.await()
        return result
    }

    fun showProperties(activity: Activity, app: N14L18App, scope: CoroutineScope, file: File) {
        val entry = FileEntry.fromFile(file)
        val msgView = TextView(activity).apply {
            setPadding(56, 28, 56, 16)
            textSize = 13.5f
            text = buildString {
                appendLine("Name: ${entry.name}")
                appendLine("Type: ${entry.typeLabel}")
                appendLine("Path: ${entry.path}")
                if (!entry.isDirectory) appendLine("Size: ${ByteSizeFormatter.formatExact(entry.size)}")
                else appendLine("Size: Calculating...")
                appendLine("Modified: ${entry.formattedDate}")
                appendLine("Hidden: ${if (entry.isHidden) "Yes" else "No"}")
                appendLine("Writable: ${if (!entry.isReadOnly) "Yes" else "No"}")
                if (entry.isSymlink) appendLine("Symbolic Link: Yes")
            }
        }
        val cancelFlag = AtomicBoolean(false)
        val dialog = AlertDialog.Builder(activity)
            .setTitle("Properties")
            .setView(msgView)
            .setPositiveButton("Copy Path") { _, _ -> copyText(activity, "Path", entry.path) }
            .setNegativeButton("Close") { _, _ -> cancelFlag.set(true) }
            .setOnDismissListener { cancelFlag.set(true) }
            .create()
        dialog.show()

        if (entry.isDirectory) {
            scope.launch(Dispatchers.IO) {
                val (bytes, files, folders) = app.folderSize.calculateStats(file, cancelFlag)
                if (!cancelFlag.get()) {
                    withContext(Dispatchers.Main) {
                        msgView.text = buildString {
                            appendLine("Name: ${entry.name}")
                            appendLine("Type: Folder")
                            appendLine("Path: ${entry.path}")
                            appendLine("Size: ${ByteSizeFormatter.formatExact(bytes)}")
                            appendLine("Contains: $files file(s), $folders folder(s)")
                            appendLine("Modified: ${entry.formattedDate}")
                            appendLine("Hidden: ${if (entry.isHidden) "Yes" else "No"}")
                            appendLine("Writable: ${if (!entry.isReadOnly) "Yes" else "No"}")
                        }
                    }
                }
            }
        }
    }
}
