package com.n14l18.filemanager.core

import java.io.File
import java.io.FileInputStream
import java.security.MessageDigest
import java.util.Locale
import java.util.UUID
import java.util.concurrent.atomic.AtomicBoolean

class DuplicateFinder {

    fun findDuplicates(
        rootDir: File,
        includeHidden: Boolean = false,
        followSymlinks: Boolean = false,
        cancelled: AtomicBoolean = AtomicBoolean(false),
        onProgress: (String) -> Unit = {}
    ): List<DuplicateGroup> {
        if (!rootDir.exists() || !rootDir.isDirectory) return emptyList()
        val sizeBuckets = mutableMapOf<Long, MutableList<File>>()
        val visited = mutableSetOf<String>()
        val stack = ArrayDeque<File>()
        stack.addLast(rootDir)
        var scanned = 0

        while (stack.isNotEmpty() && !cancelled.get()) {
            val dir = stack.removeLast()
            val canon = try { dir.canonicalPath } catch (_: Exception) { continue }
            if (!visited.add(canon)) continue
            val children = dir.listFiles() ?: continue
            for (child in children) {
                if (cancelled.get()) break
                val entry = FileEntry.fromFile(child)
                if (entry.isHidden && !includeHidden) continue
                if (entry.isDirectory) {
                    if (!entry.isSymlink || followSymlinks) stack.addLast(child)
                } else {
                    scanned++
                    if (entry.size > 0) sizeBuckets.getOrPut(entry.size) { mutableListOf() }.add(child)
                }
            }
            if (scanned % 200 == 0) onProgress("Scanned $scanned files...")
        }

        val candidates = sizeBuckets.values.filter { it.size >= 2 }.flatten()
        val hashBuckets = mutableMapOf<String, MutableList<File>>()
        candidates.forEachIndexed { idx, file ->
            if (cancelled.get()) return emptyList()
            onProgress("Hashing ${idx + 1}/${candidates.size}: ${file.name}")
            try {
                val hash = sha256(file, cancelled) ?: return@forEachIndexed
                val key = "${file.length()}:$hash"
                hashBuckets.getOrPut(key) { mutableListOf() }.add(file)
            } catch (_: Exception) { }
        }

        return hashBuckets.entries
            .filter { it.value.size >= 2 }
            .map { (key, files) ->
                val hashHex = key.substringAfter(':')
                val sorted = files.sortedBy { it.absolutePath.lowercase(Locale.ROOT) }
                DuplicateGroup(
                    hashHex = hashHex,
                    size = sorted.first().length(),
                    files = sorted.map {
                        DuplicateEntry(
                            path = it.absolutePath,
                            name = it.name,
                            folderPath = it.parent ?: "",
                            size = it.length(),
                            modified = it.lastModified(),
                            selectedForRemoval = false // Never auto-select
                        )
                    }.toMutableList()
                )
            }
            .sortedByDescending { it.wastedBytes }
    }

    private fun sha256(file: File, cancelled: AtomicBoolean): String? {
        val md = MessageDigest.getInstance("SHA-256")
        val buf = ByteArray(128 * 1024)
        FileInputStream(file).use { fis ->
            var read: Int
            while (fis.read(buf).also { read = it } > 0) {
                if (cancelled.get()) return null
                md.update(buf, 0, read)
            }
        }
        return md.digest().joinToString("") { "%02x".format(it) }
    }
}

class FolderSizeAnalyzer {

    fun calculateStats(dir: File, cancelled: AtomicBoolean = AtomicBoolean(false)): Triple<Long, Int, Int> {
        var total = 0L
        var files = 0
        var folders = 0
        val visited = mutableSetOf<String>()
        val stack = ArrayDeque<File>()
        stack.addLast(dir)

        while (stack.isNotEmpty() && !cancelled.get()) {
            val current = stack.removeLast()
            val canon = try { current.canonicalPath } catch (_: Exception) { continue }
            if (!visited.add(canon)) continue
            val children = current.listFiles() ?: continue
            for (c in children) {
                if (cancelled.get()) break
                if (c.isDirectory) {
                    folders++
                    if (!FileEntry.fromFile(c).isSymlink) stack.addLast(c)
                } else {
                    files++
                    total += c.length()
                }
            }
        }
        return Triple(total, files, folders)
    }

    fun analyze(
        rootDir: File,
        cancelled: AtomicBoolean = AtomicBoolean(false),
        onProgress: (String) -> Unit = {}
    ): FolderSizeNode {
        val visited = mutableSetOf<String>()

        fun scan(dir: File, depth: Int): FolderSizeNode {
            if (cancelled.get()) return FolderSizeNode(dir.name, dir.absolutePath, true, 0, 0, 0, 0.0)
            val canon = try { dir.canonicalPath } catch (_: Exception) { dir.absolutePath }
            if (!visited.add(canon)) return FolderSizeNode(dir.name, dir.absolutePath, true, 0, 0, 0, 0.0)
            if (depth <= 1) onProgress("Scanning ${dir.name}...")

            var size = 0L
            var fileCount = 0
            var folderCount = 0
            val rawChildren = mutableListOf<FolderSizeNode>()

            val entries = dir.listFiles() ?: emptyArray()
            for (entry in entries) {
                if (cancelled.get()) break
                if (entry.isDirectory) {
                    folderCount++
                    if (!FileEntry.fromFile(entry).isSymlink) {
                        val sub = scan(entry, depth + 1)
                        size += sub.sizeBytes
                        fileCount += sub.fileCount
                        folderCount += sub.folderCount
                        if (depth < 2) rawChildren.add(sub)
                    }
                } else {
                    fileCount++
                    val len = entry.length()
                    size += len
                    if (depth < 2) rawChildren.add(FolderSizeNode(entry.name, entry.absolutePath, false, len, 1, 0, 0.0))
                }
            }

            val top = rawChildren.sortedByDescending { it.sizeBytes }.take(60).map { child ->
                val pct = if (size > 0) child.sizeBytes.toDouble() / size * 100.0 else 0.0
                child.copy(percentOfParent = pct)
            }
            return FolderSizeNode(dir.name.ifEmpty { dir.absolutePath }, dir.absolutePath, true, size, fileCount, folderCount, 100.0, top)
        }

        return scan(rootDir, 0)
    }
}

class BatchRenameEngine {

    fun buildPreview(items: List<FileEntry>, options: BatchRenameOptions): List<BatchRenamePreview> {
        var num = options.startNumber
        val step = options.step.coerceAtLeast(1)
        val pad = options.padding.coerceIn(1, 8)
        val pattern = options.pattern.ifBlank { "{name}_{num}" }

        val proposals = items.map { item ->
            val dot = if (item.isDirectory) -1 else item.name.lastIndexOf('.')
            val ext = if (!item.isDirectory && !options.applyToExtension && dot > 0) item.name.substring(dot) else ""
            var stem = if (!item.isDirectory && !options.applyToExtension && dot > 0) item.name.substring(0, dot) else item.name

            if (options.findText.isNotEmpty()) {
                stem = stem.replace(options.findText, options.replaceText, ignoreCase = !options.caseSensitive)
            }
            var built = "${options.prefix}$stem${options.suffix}"
            if (options.useNumbering) {
                val numStr = num.toString().padStart(pad, '0')
                built = pattern.replace("{name}", built, ignoreCase = true)
                    .replace("{num}", numStr, ignoreCase = true)
                num += step
            }
            val proposedName = built + ext
            val parent = File(item.path).parentFile
            val proposedPath = File(parent, proposedName).absolutePath
            Triple(item, proposedName, proposedPath)
        }

        val counts = proposals.groupingBy { it.third }.eachCount()
        val sourceSet = items.map { it.path }.toSet()

        return proposals.map { (item, proposedName, proposedPath) ->
            val (valid, err) = PathValidator.validateName(proposedName)
            val finalErr = when {
                !valid -> err
                (counts[proposedPath] ?: 0) > 1 -> "Duplicate target name in batch."
                proposedPath != item.path && proposedPath !in sourceSet && File(proposedPath).exists() -> "Target already exists on disk."
                else -> ""
            }
            BatchRenamePreview(item.path, item.name, proposedName, proposedPath, item.isDirectory, finalErr)
        }
    }

    /**
     * Safe two-phase rename so circular swaps (e.g. A->B, B->A) never collide.
     */
    fun apply(previews: List<BatchRenamePreview>): OperationResult {
        val changing = previews.filter { it.hasChange }
        if (previews.any { it.hasError }) {
            return OperationResult(0, 0, false, previews.filter { it.hasError }.map { OperationError(it.originalPath, it.error) }, summary = "Fix conflicts before applying.")
        }

        val tempPairs = mutableListOf<Pair<BatchRenamePreview, File>>()
        val errors = mutableListOf<OperationError>()
        val committed = mutableListOf<Pair<String, String>>()

        for (item in changing) {
            val orig = File(item.originalPath)
            val tmp = File(orig.parentFile, ".n14l18_br_${UUID.randomUUID().toString().take(8)}")
            if (orig.renameTo(tmp)) tempPairs.add(item to tmp)
            else errors.add(OperationError(item.originalPath, "Could not rename '${item.originalName}'."))
        }

        for ((item, tmp) in tempPairs) {
            val dest = File(item.proposedPath)
            if (tmp.renameTo(dest)) {
                committed.add(item.originalPath to item.proposedPath)
            } else {
                tmp.renameTo(File(item.originalPath))
                errors.add(OperationError(item.proposedPath, "Could not commit '${item.proposedName}'."))
            }
        }

        return OperationResult(committed.size, 0, false, errors, committed.map { it.second }, committed, "Renamed ${committed.size} item(s)" + if (errors.isNotEmpty()) " (${errors.size} error(s))." else ".")
    }
}

sealed class SafePreview {
    data class Text(val title: String, val meta: String, val content: String, val truncated: Boolean) : SafePreview()
    data class ImageMeta(val title: String, val meta: String, val file: File) : SafePreview()
    data class InfoOnly(val title: String, val meta: String, val notice: String) : SafePreview()
}

object PreviewLoader {
    fun load(file: File): SafePreview {
        if (!file.exists()) return SafePreview.InfoOnly(file.name, "", "File no longer exists.")
        val ext = file.name.substringAfterLast('.', "").lowercase(Locale.ROOT)
        val meta = "${FileEntry.describeExtension(ext)} • ${ByteSizeFormatter.formatExact(file.length())} • ${FileEntry.formatDate(file.lastModified())}"

        if (file.isDirectory) return SafePreview.InfoOnly(file.name, "Folder", "Tap Folder Size Analyser to inspect recursive size.")
        if (ext in AppBrand.IMAGE_EXTENSIONS) return SafePreview.ImageMeta(file.name, meta, file)
        if (ext in AppBrand.AUDIO_EXTENSIONS || ext in AppBrand.VIDEO_EXTENSIONS) {
            return SafePreview.InfoOnly(file.name, meta, "Media playback is not embedded to keep N14L18 lightweight. Tap 'Open with App' to play it.")
        }
        if (ext == "pdf") {
            return SafePreview.InfoOnly(file.name, meta, "PDF rendering is not bundled offline. Tap 'Open with App' to view it in your PDF reader.")
        }
        if (ext in AppBrand.TEXT_EXTENSIONS) {
            return try {
                val limit = file.length().coerceAtMost(AppBrand.MAX_TEXT_PREVIEW_BYTES.toLong()).toInt()
                val buf = ByteArray(limit)
                var total = 0
                FileInputStream(file).use { fis ->
                    while (total < limit) {
                        val n = fis.read(buf, total, limit - total)
                        if (n <= 0) break
                        total += n
                    }
                }
                if (buf.copyOf(total.coerceAtMost(2048)).any { it == 0.toByte() }) {
                    return SafePreview.InfoOnly(file.name, meta, "File contains binary data and cannot be previewed safely as text.")
                }
                SafePreview.Text(file.name, meta, String(buf, 0, total, Charsets.UTF_8), file.length() > AppBrand.MAX_TEXT_PREVIEW_BYTES)
            } catch (e: Exception) {
                SafePreview.InfoOnly(file.name, meta, "Unable to read preview: ${e.message}")
            }
        }
        return SafePreview.InfoOnly(file.name, meta, "No safe built-in preview for this file type. Tap 'Open with App' to open it externally.")
    }
}
