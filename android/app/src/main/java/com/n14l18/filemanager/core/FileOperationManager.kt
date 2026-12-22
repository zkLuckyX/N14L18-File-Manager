package com.n14l18.filemanager.core

import java.io.File
import java.io.FileInputStream
import java.io.FileOutputStream
import java.util.UUID
import java.util.concurrent.atomic.AtomicBoolean

/**
 * Reliable streaming file operations engine (1 MB buffer, copy-verify-delete cross-storage move,
 * conflict prompts, symlink loop protection, partial-failure summaries, cancellation).
 */
class FileOperationManager(private val logger: AppLogger? = null) {

    fun copyOrMove(
        sources: List<File>,
        destDir: File,
        isMove: Boolean,
        followSymlinks: Boolean,
        cancelled: AtomicBoolean,
        conflictResolver: (ConflictRequest) -> ConflictResponse,
        onProgress: (currentName: String, doneBytes: Long, totalBytes: Long) -> Unit
    ): OperationResult {
        if (!destDir.exists() || !destDir.isDirectory) {
            return OperationResult(0, 0, false, listOf(OperationError(destDir.path, "Destination folder not found.")), summary = "Destination folder does not exist.")
        }

        val totalBytes = estimateBytes(sources, followSymlinks, cancelled)
        var doneBytes = 0L
        var succeeded = 0
        var skipped = 0
        var isCancelled = false
        val errors = mutableListOf<OperationError>()
        val targetPaths = mutableListOf<String>()
        val movedPairs = mutableListOf<Pair<String, String>>()
        var applyAll: ConflictChoice? = null

        fun resolveConflict(src: File, dst: File): ConflictChoice {
            applyAll?.let { return it }
            val req = ConflictRequest(
                sourcePath = src.absolutePath,
                destPath = dst.absolutePath,
                isDirectory = src.isDirectory,
                sourceSize = if (src.isDirectory) 0L else src.length(),
                sourceModified = src.lastModified(),
                destSize = if (dst.isDirectory) 0L else dst.length(),
                destModified = dst.lastModified(),
                suggestedUniquePath = PathValidator.getUniquePath(dst).absolutePath
            )
            val resp = conflictResolver(req)
            if (resp.applyToAll && resp.choice != ConflictChoice.CANCEL) {
                applyAll = resp.choice
            }
            return resp.choice
        }

        fun transferFile(src: File, initialDst: File): Pair<Boolean, String?> {
            if (cancelled.get()) { isCancelled = true; return false to null }
            var dst = initialDst
            if (dst.exists()) {
                when (resolveConflict(src, dst)) {
                    ConflictChoice.CANCEL -> { isCancelled = true; return false to null }
                    ConflictChoice.SKIP -> { skipped++; return false to null }
                    ConflictChoice.KEEP_BOTH -> dst = PathValidator.getUniquePath(dst)
                    ConflictChoice.REPLACE -> if (dst.isDirectory) {
                        errors.add(OperationError(dst.path, "Cannot replace a folder with a file."))
                        return false to null
                    }
                }
            }

            dst.parentFile?.mkdirs()
            onProgress(src.name, doneBytes, totalBytes)

            if (isMove) {
                val len = src.length()
                val sameTarget = dst.exists() && dst.delete()
                if (!dst.exists() && src.renameTo(dst)) {
                    doneBytes += len
                    onProgress(src.name, doneBytes, totalBytes)
                    return true to dst.absolutePath
                }
                if (sameTarget) {
                    // Fallback to streaming copy-verify-delete below
                }
            }

            val expectedLen = src.length()
            val tempFile = File(dst.parentFile, ".${dst.name}.n14l18tmp_${UUID.randomUUID().toString().take(8)}")
            return try {
                val buf = ByteArray(AppBrand.COPY_BUFFER_BYTES)
                FileInputStream(src).use { input ->
                    FileOutputStream(tempFile).use { output ->
                        var read: Int
                        while (input.read(buf).also { read = it } > 0) {
                            if (cancelled.get()) {
                                isCancelled = true
                                tempFile.delete()
                                return false to null
                            }
                            output.write(buf, 0, read)
                            doneBytes += read
                            onProgress(src.name, doneBytes, totalBytes)
                        }
                        output.fd.sync()
                    }
                }
                if (tempFile.length() != expectedLen) {
                    tempFile.delete()
                    errors.add(OperationError(src.path, "Copy verification failed (size mismatch)."))
                    return false to null
                }
                tempFile.setLastModified(src.lastModified())
                if (dst.exists()) dst.delete()
                if (!tempFile.renameTo(dst)) {
                    tempFile.delete()
                    errors.add(OperationError(dst.path, "Could not finalize destination file."))
                    return false to null
                }
                if (isMove && !src.delete()) {
                    errors.add(OperationError(src.path, "Copied safely, but could not remove original file."))
                }
                true to dst.absolutePath
            } catch (e: Exception) {
                tempFile.delete()
                logger?.error("Transfer failed for ${src.path}", e)
                errors.add(OperationError(src.path, e.message ?: "I/O error"))
                false to null
            }
        }

        fun transferDir(src: File, initialDst: File, visited: MutableSet<String>): Pair<Boolean, String?> {
            if (cancelled.get()) { isCancelled = true; return false to null }
            val canonical = try { src.canonicalPath } catch (_: Exception) { src.absolutePath }
            if (!visited.add(canonical)) { skipped++; return false to null }

            val entry = FileEntry.fromFile(src)
            if (entry.isSymlink && !followSymlinks) {
                skipped++
                errors.add(OperationError(src.path, "Skipped symbolic link folder to prevent cycles."))
                return false to null
            }

            var dst = initialDst
            if (dst.exists()) {
                if (dst.isFile) {
                    errors.add(OperationError(dst.path, "A file with the same name exists at the destination."))
                    return false to null
                }
                when (resolveConflict(src, dst)) {
                    ConflictChoice.CANCEL -> { isCancelled = true; return false to null }
                    ConflictChoice.SKIP -> { skipped++; return false to null }
                    ConflictChoice.KEEP_BOTH -> dst = PathValidator.getUniquePath(dst)
                    ConflictChoice.REPLACE -> { /* Merge entries while prompting on file conflicts */ }
                }
            }
            dst.mkdirs()

            var hadIssue = false
            val children = src.listFiles() ?: emptyArray()
            for (child in children) {
                if (cancelled.get()) { isCancelled = true; break }
                val targetChild = File(dst, child.name)
                if (child.isDirectory) {
                    val (ok, _) = transferDir(child, targetChild, visited)
                    if (!ok) hadIssue = true
                } else {
                    val (ok, _) = transferFile(child, targetChild)
                    if (ok) succeeded++ else hadIssue = true
                }
            }

            if (isMove && !isCancelled && !hadIssue) {
                val remaining = src.listFiles()
                if (remaining == null || remaining.isEmpty()) src.delete()
            }
            return (!hadIssue && !isCancelled) to dst.absolutePath
        }

        for (src in sources) {
            if (cancelled.get()) { isCancelled = true; break }
            if (!src.exists()) {
                errors.add(OperationError(src.path, "Source item not found."))
                continue
            }
            var dst = File(destDir, src.name)
            if (src.isDirectory && PathValidator.isSameOrSubdirectory(src, destDir)) {
                errors.add(OperationError(src.path, "Cannot copy or move a folder into itself or a subfolder."))
                continue
            }
            if (isMove && PathValidator.areSamePath(src, dst)) { skipped++; continue }
            if (!isMove && PathValidator.areSamePath(src, dst)) dst = PathValidator.getUniquePath(dst)

            if (src.isDirectory) {
                // Fast atomic rename for same-volume folder move
                if (isMove && !dst.exists() && src.renameTo(dst)) {
                    succeeded++
                    targetPaths.add(dst.absolutePath)
                    movedPairs.add(src.absolutePath to dst.absolutePath)
                } else {
                    val (ok, finalPath) = transferDir(src, dst, mutableSetOf())
                    if (finalPath != null) {
                        targetPaths.add(finalPath)
                        if (isMove && ok) movedPairs.add(src.absolutePath to finalPath)
                    }
                }
            } else {
                val (ok, finalPath) = transferFile(src, dst)
                if (ok && finalPath != null) {
                    succeeded++
                    targetPaths.add(finalPath)
                    if (isMove) movedPairs.add(src.absolutePath to finalPath)
                }
            }
        }

        val verb = if (isMove) "Moved" else "Copied"
        val summary = when {
            isCancelled -> "Cancelled after $succeeded item(s)."
            errors.isEmpty() -> "$verb $succeeded item(s)" + if (skipped > 0) ", skipped $skipped." else "."
            else -> "$verb $succeeded item(s) with ${errors.size} error(s)."
        }
        return OperationResult(succeeded, skipped, isCancelled, errors, targetPaths, movedPairs, summary)
    }

    fun rename(source: File, newName: String): OperationResult {
        val (valid, err) = PathValidator.validateName(newName)
        if (!valid) return OperationResult(0, 0, false, listOf(OperationError(source.path, err)), summary = err)
        if (!source.exists()) return OperationResult(0, 0, false, listOf(OperationError(source.path, "Item not found.")), summary = "Item no longer exists.")
        val parent = source.parentFile ?: return OperationResult(0, 0, false, listOf(OperationError(source.path, "No parent folder.")), summary = "Cannot determine parent folder.")
        if (source.name == newName) return OperationResult(0, 0, false, emptyList(), listOf(source.absolutePath), summary = "Name unchanged.")

        val target = File(parent, newName)
        val caseOnly = source.name.equals(newName, ignoreCase = true)
        if (!caseOnly && target.exists()) {
            val msg = "An item named '$newName' already exists."
            return OperationResult(0, 0, false, listOf(OperationError(target.path, msg)), summary = msg)
        }

        val renamedOk = if (caseOnly) {
            val tmp = File(parent, ".n14l18_ren_${UUID.randomUUID().toString().take(8)}")
            source.renameTo(tmp) && tmp.renameTo(target)
        } else {
            source.renameTo(target)
        }

        return if (renamedOk) {
            OperationResult(1, 0, false, emptyList(), listOf(target.absolutePath), listOf(source.absolutePath to target.absolutePath), "Renamed to '$newName'.")
        } else {
            OperationResult(0, 0, false, listOf(OperationError(source.path, "Rename failed.")), summary = "Could not rename '${source.name}'.")
        }
    }

    fun createFolder(parent: File, name: String): OperationResult {
        val (valid, err) = PathValidator.validateName(name)
        if (!valid) return OperationResult(0, 0, false, listOf(OperationError(parent.path, err)), summary = err)
        val target = File(parent, name)
        if (target.exists()) return OperationResult(0, 0, false, listOf(OperationError(target.path, "Already exists.")), summary = "'$name' already exists.")
        return if (target.mkdirs()) {
            OperationResult(1, 0, false, emptyList(), listOf(target.absolutePath), summary = "Created folder '$name'.")
        } else {
            OperationResult(0, 0, false, listOf(OperationError(target.path, "Could not create folder.")), summary = "Could not create folder '$name'.")
        }
    }

    fun createTextFile(parent: File, name: String): OperationResult {
        val (valid, err) = PathValidator.validateName(name)
        if (!valid) return OperationResult(0, 0, false, listOf(OperationError(parent.path, err)), summary = err)
        val target = File(parent, name)
        if (target.exists()) return OperationResult(0, 0, false, listOf(OperationError(target.path, "Already exists.")), summary = "'$name' already exists.")
        return try {
            target.createNewFile()
            OperationResult(1, 0, false, emptyList(), listOf(target.absolutePath), summary = "Created '$name'.")
        } catch (e: Exception) {
            OperationResult(0, 0, false, listOf(OperationError(target.path, e.message ?: "Error")), summary = "Could not create '$name'.")
        }
    }

    fun permanentDelete(targets: List<File>, cancelled: AtomicBoolean = AtomicBoolean(false)): OperationResult {
        var succeeded = 0
        val errors = mutableListOf<OperationError>()
        for (target in targets) {
            if (cancelled.get()) return OperationResult(succeeded, 0, true, errors, summary = "Cancelled after deleting $succeeded item(s).")
            if (!target.exists()) {
                errors.add(OperationError(target.path, "Item no longer exists."))
                continue
            }
            val ok = try {
                if (target.isDirectory) target.deleteRecursively() else target.delete()
            } catch (e: Exception) {
                errors.add(OperationError(target.path, e.message ?: "Delete failed"))
                false
            }
            if (ok) succeeded++ else errors.add(OperationError(target.path, "Could not delete '${target.name}'."))
        }
        return OperationResult(succeeded, 0, false, errors, summary = "Permanently deleted $succeeded item(s)" + if (errors.isNotEmpty()) " (${errors.size} error(s))." else ".")
    }

    private fun estimateBytes(sources: List<File>, followSymlinks: Boolean, cancelled: AtomicBoolean): Long {
        var total = 0L
        val visited = mutableSetOf<String>()
        val stack = ArrayDeque<File>()
        sources.forEach { stack.addLast(it) }
        while (stack.isNotEmpty() && !cancelled.get()) {
            val f = stack.removeLast()
            if (f.isFile) { total += f.length(); continue }
            if (!f.isDirectory) continue
            val canon = try { f.canonicalPath } catch (_: Exception) { continue }
            if (!visited.add(canon)) continue
            if (!followSymlinks && FileEntry.fromFile(f).isSymlink) continue
            f.listFiles()?.forEach { stack.addLast(it) }
        }
        return total
    }
}
