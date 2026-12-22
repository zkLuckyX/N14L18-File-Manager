package com.n14l18.filemanager.core

import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.UUID

class AppLogger(val logsDir: File) {
    private val timeFmt = ThreadLocal.withInitial { SimpleDateFormat("yyyy-MM-dd HH:mm:ss", Locale.US) }

    @Synchronized
    fun info(msg: String) = write("INFO", msg)

    @Synchronized
    fun error(msg: String, t: Throwable? = null) = write("ERROR", if (t == null) msg else "$msg | ${t.javaClass.simpleName}: ${t.message}")

    @Synchronized
    fun clear() {
        logsDir.listFiles()?.forEach { if (it.name.endsWith(".log")) it.delete() }
    }

    private fun write(level: String, msg: String) {
        try {
            logsDir.mkdirs()
            val file = File(logsDir, "n14l18.log")
            if (file.exists() && file.length() > 1024 * 1024) {
                val backup = File(logsDir, "n14l18-prev.log")
                backup.delete()
                file.renameTo(backup)
            }
            val clean = msg.replace('\n', ' ').replace('\r', ' ').take(1000)
            file.appendText("${timeFmt.get()?.format(Date())} [$level] $clean\n")
        } catch (_: Exception) { }
    }
}

class SettingsStore(private val file: File) {
    fun load(): AppSettings {
        if (!file.exists()) return AppSettings()
        return try {
            val o = JSONObject(file.readText())
            AppSettings(
                themeMode = runCatching { ThemeMode.valueOf(o.optString("themeMode", "SYSTEM")) }.getOrDefault(ThemeMode.SYSTEM),
                accentName = o.optString("accentName", "Steel Blue").let { AppBrand.accentByName(it).name },
                viewMode = runCatching { ViewMode.valueOf(o.optString("viewMode", "LIST")) }.getOrDefault(ViewMode.LIST),
                sortColumn = runCatching { SortColumn.valueOf(o.optString("sortColumn", "NAME")) }.getOrDefault(SortColumn.NAME),
                sortOrder = runCatching { SortOrder.valueOf(o.optString("sortOrder", "ASC")) }.getOrDefault(SortOrder.ASC),
                foldersFirst = o.optBoolean("foldersFirst", true),
                showHiddenFiles = o.optBoolean("showHiddenFiles", false),
                showFileExtensions = o.optBoolean("showFileExtensions", true),
                confirmTrashDelete = o.optBoolean("confirmTrashDelete", true),
                confirmPermanentDelete = o.optBoolean("confirmPermanentDelete", true),
                followSymlinks = o.optBoolean("followSymlinks", false),
                trackRecentFolders = o.optBoolean("trackRecentFolders", true)
            )
        } catch (_: Exception) {
            runCatching { file.copyTo(File(file.parentFile, "${file.name}.bak"), overwrite = true) }
            AppSettings()
        }
    }

    fun save(s: AppSettings) {
        try {
            file.parentFile?.mkdirs()
            val o = JSONObject().apply {
                put("themeMode", s.themeMode.name)
                put("accentName", s.accentName)
                put("viewMode", s.viewMode.name)
                put("sortColumn", s.sortColumn.name)
                put("sortOrder", s.sortOrder.name)
                put("foldersFirst", s.foldersFirst)
                put("showHiddenFiles", s.showHiddenFiles)
                put("showFileExtensions", s.showFileExtensions)
                put("confirmTrashDelete", s.confirmTrashDelete)
                put("confirmPermanentDelete", s.confirmPermanentDelete)
                put("followSymlinks", s.followSymlinks)
                put("trackRecentFolders", s.trackRecentFolders)
            }
            val tmp = File(file.parentFile, "${file.name}.tmp")
            tmp.writeText(o.toString(2))
            tmp.renameTo(file)
        } catch (_: Exception) { }
    }
}

class BookmarkStore(private val file: File) {
    fun load(): MutableList<Bookmark> {
        if (!file.exists()) return mutableListOf()
        return try {
            val arr = JSONArray(file.readText())
            val out = mutableListOf<Bookmark>()
            for (i in 0 until arr.length()) {
                val o = arr.getJSONObject(i)
                out.add(Bookmark(o.getString("id"), o.getString("label"), o.getString("path"), o.optInt("order", i)))
            }
            out.sortedBy { it.order }.toMutableList()
        } catch (_: Exception) { mutableListOf() }
    }

    fun save(list: List<Bookmark>) {
        try {
            file.parentFile?.mkdirs()
            val arr = JSONArray()
            list.forEachIndexed { idx, b ->
                arr.put(JSONObject().apply {
                    put("id", b.id); put("label", b.label); put("path", b.path); put("order", idx)
                })
            }
            file.writeText(arr.toString(2))
        } catch (_: Exception) { }
    }

    fun add(path: String, label: String? = null): Bookmark {
        val list = load()
        list.firstOrNull { it.path == path }?.let { return it }
        val b = Bookmark(label = label?.ifBlank { null } ?: File(path).name.ifEmpty { path }, path = path, order = list.size)
        list.add(b)
        save(list)
        return b
    }

    fun remove(id: String) {
        val list = load().filter { it.id != id }
        save(list)
    }

    fun rename(id: String, newLabel: String) {
        if (newLabel.isBlank()) return
        val list = load().map { if (it.id == id) it.copy(label = newLabel.trim()) else it }
        save(list)
    }
}

class RecentStore(private val file: File) {
    fun load(): MutableList<String> {
        if (!file.exists()) return mutableListOf()
        return try {
            val arr = JSONArray(file.readText())
            (0 until arr.length()).map { arr.getString(it) }.toMutableList()
        } catch (_: Exception) { mutableListOf() }
    }

    fun record(path: String) {
        if (path.isBlank() || path == AppBrand.HOME_URI) return
        val list = load()
        list.removeAll { it == path }
        list.add(0, path)
        while (list.size > 15) list.removeAt(list.lastIndex)
        save(list)
    }

    fun clear() = save(emptyList())

    private fun save(list: List<String>) {
        try {
            file.parentFile?.mkdirs()
            val arr = JSONArray()
            list.forEach { arr.put(it) }
            file.writeText(arr.toString())
        } catch (_: Exception) { }
    }
}

/**
 * Local recoverable trash manager so normal deletion moves items into N14L18 Trash
 * with full Restore support instead of silently destroying files.
 */
class TrashManager(private val trashRoot: File, private val fileOps: FileOperationManager = FileOperationManager()) {
    private val indexFile = File(trashRoot, "index.tsv")

    fun list(): MutableList<TrashEntry> {
        if (!indexFile.exists()) return mutableListOf()
        return try {
            val out = mutableListOf<TrashEntry>()
            indexFile.readLines(Charsets.UTF_8).forEach { line ->
                if (line.isBlank()) return@forEach
                val cols = line.split('\t')
                if (cols.size < 7) return@forEach
                val entry = TrashEntry(
                    id = cols[0],
                    originalPath = java.net.URLDecoder.decode(cols[1], "UTF-8"),
                    trashPath = java.net.URLDecoder.decode(cols[2], "UTF-8"),
                    name = java.net.URLDecoder.decode(cols[3], "UTF-8"),
                    isDirectory = cols[4].toBoolean(),
                    size = cols[5].toLongOrNull() ?: 0L,
                    deletedAt = cols[6].toLongOrNull() ?: 0L
                )
                if (File(entry.trashPath).exists()) out.add(entry)
            }
            out.sortedByDescending { it.deletedAt }.toMutableList()
        } catch (_: Exception) { mutableListOf() }
    }

    fun moveToTrash(files: List<File>): OperationResult {
        trashRoot.mkdirs()
        val entries = list()
        val errors = mutableListOf<OperationError>()
        val movedPairs = mutableListOf<Pair<String, String>>()
        var succeeded = 0

        for (src in files) {
            if (!src.exists()) {
                errors.add(OperationError(src.path, "Item not found."))
                continue
            }
            val id = UUID.randomUUID().toString()
            val dest = File(trashRoot, "${id}_${src.name}")
            val len = if (src.isDirectory) FolderSizeAnalyzer().calculateStats(src).first else src.length()

            var moved = src.renameTo(dest)
            if (!moved) {
                // Cross-filesystem fallback: streaming copy-verify-delete
                val res = fileOps.copyOrMove(listOf(src), trashRoot, isMove = true, followSymlinks = false,
                    cancelled = java.util.concurrent.atomic.AtomicBoolean(false),
                    conflictResolver = { ConflictResponse(ConflictChoice.KEEP_BOTH, false) },
                    onProgress = { _, _, _ -> })
                if (res.succeeded > 0 && res.targetPaths.isNotEmpty()) {
                    File(res.targetPaths.first()).renameTo(dest)
                    moved = dest.exists()
                }
            }
            if (moved) {
                entries.add(0, TrashEntry(id, src.absolutePath, dest.absolutePath, src.name, dest.isDirectory, len, System.currentTimeMillis()))
                movedPairs.add(src.absolutePath to dest.absolutePath)
                succeeded++
            } else {
                errors.add(OperationError(src.path, "Could not move '${src.name}' to Trash."))
            }
        }
        save(entries)
        return OperationResult(succeeded, 0, false, errors, movedPairs.map { it.second }, movedPairs, "Moved $succeeded item(s) to Trash.")
    }

    fun restore(entry: TrashEntry): OperationResult {
        val trashFile = File(entry.trashPath)
        if (!trashFile.exists()) return OperationResult(0, 0, false, listOf(OperationError(entry.originalPath, "Trash item missing.")), summary = "Trash item no longer exists.")
        val targetDesired = File(entry.originalPath)
        targetDesired.parentFile?.mkdirs()
        val finalTarget = if (targetDesired.exists()) PathValidator.getUniquePath(targetDesired) else targetDesired
        val ok = trashFile.renameTo(finalTarget) || run {
            val res = fileOps.copyOrMove(listOf(trashFile), finalTarget.parentFile!!, isMove = true, followSymlinks = false,
                cancelled = java.util.concurrent.atomic.AtomicBoolean(false),
                conflictResolver = { ConflictResponse(ConflictChoice.KEEP_BOTH, false) },
                onProgress = { _, _, _ -> })
            res.succeeded > 0
        }
        if (ok) {
            save(list().filter { it.id != entry.id })
            return OperationResult(1, 0, false, emptyList(), listOf(finalTarget.absolutePath), summary = "Restored '${entry.name}'.")
        }
        return OperationResult(0, 0, false, listOf(OperationError(entry.originalPath, "Restore failed.")), summary = "Could not restore '${entry.name}'.")
    }

    fun deletePermanently(entry: TrashEntry): OperationResult {
        val res = fileOps.permanentDelete(listOf(File(entry.trashPath)))
        save(list().filter { it.id != entry.id })
        return res
    }

    fun emptyTrash(): OperationResult {
        val all = list()
        val res = fileOps.permanentDelete(all.map { File(it.trashPath) })
        save(emptyList())
        return res
    }

    private fun save(entries: List<TrashEntry>) {
        try {
            trashRoot.mkdirs()
            val content = entries.joinToString("\n") { e ->
                listOf(
                    e.id,
                    java.net.URLEncoder.encode(e.originalPath, "UTF-8"),
                    java.net.URLEncoder.encode(e.trashPath, "UTF-8"),
                    java.net.URLEncoder.encode(e.name, "UTF-8"),
                    e.isDirectory.toString(),
                    e.size.toString(),
                    e.deletedAt.toString()
                ).joinToString("\t")
            }
            val tmp = File(trashRoot, "index.tsv.tmp")
            tmp.writeText(content, Charsets.UTF_8)
            tmp.renameTo(indexFile)
        } catch (_: Exception) { }
    }
}

class UndoManager {
    private val undoStack = ArrayDeque<UndoRecord>()
    private val redoStack = ArrayDeque<UndoRecord>()

    val canUndo: Boolean get() = undoStack.isNotEmpty()
    val canRedo: Boolean get() = redoStack.isNotEmpty()
    val nextUndoLabel: String? get() = undoStack.lastOrNull()?.description

    fun record(record: UndoRecord) {
        if (record.pairs.isEmpty()) return
        undoStack.addLast(record)
        while (undoStack.size > AppBrand.MAX_UNDO_ITEMS) undoStack.removeFirst()
        redoStack.clear()
    }

    fun undo(trash: TrashManager): Pair<Boolean, String> {
        val rec = undoStack.removeLastOrNull() ?: return false to "Nothing to undo."
        var okCount = 0
        val errors = mutableListOf<String>()

        if (rec.kind == UndoKind.TRASH) {
            rec.pairs.forEach { (orig, trashed) ->
                val found = trash.list().firstOrNull { it.trashPath == trashed }
                if (found != null && trash.restore(found).succeeded > 0) okCount++
                else errors.add(File(orig).name)
            }
        } else {
            for ((orig, curr) in rec.pairs.asReversed()) {
                val src = File(curr)
                val dst = File(orig)
                if (src.exists() && !dst.exists() && src.renameTo(dst)) okCount++
                else errors.add(src.name)
            }
        }
        if (okCount > 0) redoStack.addLast(rec)
        return (errors.isEmpty() && okCount > 0) to if (errors.isEmpty()) "Undid: ${rec.description}" else "Partially undid (${errors.size} failed)"
    }

    fun redo(trash: TrashManager): Pair<Boolean, String> {
        val rec = redoStack.removeLastOrNull() ?: return false to "Nothing to redo."
        var okCount = 0
        if (rec.kind == UndoKind.TRASH) {
            val res = trash.moveToTrash(rec.pairs.map { File(it.first) })
            okCount = res.succeeded
        } else {
            for ((orig, curr) in rec.pairs) {
                val src = File(orig)
                val dst = File(curr)
                if (src.exists() && !dst.exists() && src.renameTo(dst)) okCount++
            }
        }
        if (okCount > 0) undoStack.addLast(rec)
        return (okCount > 0) to if (okCount > 0) "Redid: ${rec.description}" else "Could not redo."
    }
}
