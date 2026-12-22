package com.n14l18.filemanager.core

import java.io.BufferedInputStream
import java.io.BufferedOutputStream
import java.io.File
import java.io.FileInputStream
import java.io.FileOutputStream
import java.util.UUID
import java.util.concurrent.atomic.AtomicBoolean
import java.util.zip.ZipEntry
import java.util.zip.ZipFile
import java.util.zip.ZipOutputStream

data class ZipItemSummary(val name: String, val uncompressedSize: Long, val isDirectory: Boolean)

class ArchiveManager {

    fun listZipEntries(zipFile: File): List<ZipItemSummary> {
        ZipFile(zipFile).use { zf ->
            val list = mutableListOf<ZipItemSummary>()
            val entries = zf.entries()
            while (entries.hasMoreElements()) {
                val e = entries.nextElement()
                list.add(ZipItemSummary(e.name, e.size.coerceAtLeast(0L), e.isDirectory))
            }
            return list
        }
    }

    fun createZip(
        sources: List<File>,
        destZip: File,
        cancelled: AtomicBoolean = AtomicBoolean(false),
        onProgress: (current: String, done: Int, total: Int) -> Unit = { _, _, _ -> }
    ): OperationResult {
        val files = mutableListOf<Pair<File, String>>()
        val errors = mutableListOf<OperationError>()
        val visited = mutableSetOf<String>()

        fun collect(file: File, entryPrefix: String) {
            if (cancelled.get()) return
            if (!file.exists()) {
                errors.add(OperationError(file.path, "Source not found."))
                return
            }
            if (file.isFile) {
                files.add(file to entryPrefix)
                return
            }
            val canon = try { file.canonicalPath } catch (_: Exception) { return }
            if (!visited.add(canon)) return
            file.listFiles()?.forEach { child ->
                collect(child, if (entryPrefix.isEmpty()) child.name else "$entryPrefix/${child.name}")
            }
        }

        sources.forEach { collect(it, it.name) }
        val total = files.size.coerceAtLeast(1)
        val tmpZip = File(destZip.parentFile ?: destZip.absoluteFile.parentFile, ".n14l18_zip_${UUID.randomUUID().toString().take(8)}.tmp")
        var succeeded = 0

        return try {
            destZip.parentFile?.mkdirs()
            ZipOutputStream(BufferedOutputStream(FileOutputStream(tmpZip))).use { zos ->
                val buf = ByteArray(64 * 1024)
                files.forEachIndexed { idx, (file, entryName) ->
                    if (cancelled.get()) {
                        tmpZip.delete()
                        return OperationResult(succeeded, 0, true, errors, summary = "ZIP creation cancelled.")
                    }
                    if (PathValidator.areSamePath(file, destZip)) return@forEachIndexed
                    onProgress(entryName, idx, total)
                    try {
                        zos.putNextEntry(ZipEntry(entryName.replace('\\', '/')))
                        BufferedInputStream(FileInputStream(file)).use { bis ->
                            var read: Int
                            while (bis.read(buf).also { read = it } > 0) {
                                zos.write(buf, 0, read)
                            }
                        }
                        zos.closeEntry()
                        succeeded++
                    } catch (e: Exception) {
                        errors.add(OperationError(file.path, e.message ?: "Failed adding file to ZIP"))
                    }
                }
            }
            val finalZip = if (destZip.exists()) PathValidator.getUniquePath(destZip) else destZip
            if (!tmpZip.renameTo(finalZip)) {
                tmpZip.delete()
                return OperationResult(0, 0, false, listOf(OperationError(destZip.path, "Could not finalize ZIP file.")), summary = "Failed to save ZIP.")
            }
            OperationResult(succeeded, 0, false, errors, listOf(finalZip.absolutePath), summary = "Created ${finalZip.name} ($succeeded file(s)).")
        } catch (e: Exception) {
            tmpZip.delete()
            OperationResult(succeeded, 0, false, errors + OperationError(destZip.path, e.message ?: "ZIP creation error"), summary = "Failed creating ZIP archive.")
        }
    }

    fun extractZip(
        zipFile: File,
        destDir: File,
        cancelled: AtomicBoolean = AtomicBoolean(false),
        conflictResolver: (ConflictRequest) -> ConflictResponse,
        onProgress: (current: String, done: Int, total: Int) -> Unit = { _, _, _ -> }
    ): OperationResult {
        destDir.mkdirs()
        val errors = mutableListOf<OperationError>()
        var succeeded = 0
        var skipped = 0
        var applyAll: ConflictChoice? = null

        return try {
            ZipFile(zipFile).use { zf ->
                val total = zf.size().coerceAtLeast(1)
                var idx = 0
                val entries = zf.entries()
                val buf = ByteArray(64 * 1024)

                while (entries.hasMoreElements()) {
                    if (cancelled.get()) {
                        return OperationResult(succeeded, skipped, true, errors, listOf(destDir.absolutePath), summary = "Extraction cancelled after $succeeded file(s).")
                    }
                    val entry = entries.nextElement()
                    idx++
                    onProgress(entry.name, idx, total)

                    val safeTarget = PathValidator.sanitizeArchiveEntryPath(destDir, entry.name)
                    if (safeTarget == null) {
                        errors.add(OperationError(entry.name, "Blocked unsafe archive entry (path traversal / Zip Slip)."))
                        continue
                    }

                    if (entry.isDirectory) {
                        safeTarget.mkdirs()
                        continue
                    }

                    var target = safeTarget
                    if (target.exists()) {
                        val choice = applyAll ?: run {
                            val resp = conflictResolver(
                                ConflictRequest(
                                    sourcePath = "${zipFile.name}:${entry.name}",
                                    destPath = safeTarget.absolutePath,
                                    isDirectory = false,
                                    sourceSize = entry.size.coerceAtLeast(0L),
                                    sourceModified = entry.time,
                                    destSize = safeTarget.length(),
                                    destModified = safeTarget.lastModified(),
                                    suggestedUniquePath = PathValidator.getUniquePath(safeTarget).absolutePath
                                )
                            )
                            if (resp.applyToAll && resp.choice != ConflictChoice.CANCEL) applyAll = resp.choice
                            resp.choice
                        }
                        when (choice) {
                            ConflictChoice.CANCEL -> return OperationResult(succeeded, skipped, true, errors, listOf(destDir.absolutePath), summary = "Extraction cancelled.")
                            ConflictChoice.SKIP -> { skipped++; continue }
                            ConflictChoice.KEEP_BOTH -> target = PathValidator.getUniquePath(target)
                            ConflictChoice.REPLACE -> { /* overwrite explicitly approved */ }
                        }
                    }

                    try {
                        target.parentFile?.mkdirs()
                        zf.getInputStream(entry).use { input ->
                            BufferedOutputStream(FileOutputStream(target)).use { output ->
                                var read: Int
                                while (input.read(buf).also { read = it } > 0) {
                                    output.write(buf, 0, read)
                                }
                            }
                        }
                        succeeded++
                    } catch (e: Exception) {
                        errors.add(OperationError(entry.name, e.message ?: "Extraction failed"))
                    }
                }
            }
            val msg = buildString {
                append("Extracted $succeeded file(s)")
                if (skipped > 0) append(", skipped $skipped")
                if (errors.isNotEmpty()) append(", ${errors.size} error(s)")
                append('.')
            }
            OperationResult(succeeded, skipped, false, errors, listOf(destDir.absolutePath), summary = msg)
        } catch (e: Exception) {
            OperationResult(0, skipped, false, errors + OperationError(zipFile.path, "Corrupted or invalid ZIP archive: ${e.message}"), summary = "Invalid or corrupted ZIP archive.")
        }
    }
}
