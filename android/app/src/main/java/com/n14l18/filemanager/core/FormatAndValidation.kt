package com.n14l18.filemanager.core

import java.io.File
import java.util.Locale
import java.util.UUID

object ByteSizeFormatter {
    private val units = arrayOf("B", "KB", "MB", "GB", "TB", "PB")

    fun format(bytes: Long): String {
        val safe = bytes.coerceAtLeast(0L)
        if (safe < 1024L) return "$safe B"
        var value = safe.toDouble()
        var idx = 0
        while (value >= 1024.0 && idx < units.lastIndex) {
            value /= 1024.0
            idx++
        }
        return when {
            value >= 100 -> String.format(Locale.US, "%.0f %s", value, units[idx])
            value >= 10 -> String.format(Locale.US, "%.1f %s", value, units[idx])
            else -> String.format(Locale.US, "%.2f %s", value, units[idx])
        }
    }

    fun formatExact(bytes: Long): String = "${format(bytes)} (${String.format(Locale.US, "%,d", bytes.coerceAtLeast(0))} bytes)"
}

object PathValidator {
    private val illegalChars = charArrayOf('/', '\\', '\u0000', ':', '*', '?', '"', '<', '>', '|')

    fun validateName(name: String?): Pair<Boolean, String> {
        if (name.isNullOrBlank()) return false to "Name cannot be empty."
        if (name == "." || name == "..") return false to "Name cannot be '.' or '..'."
        if (name.length > 255) return false to "Name cannot exceed 255 characters."
        for (c in name) {
            if (c.code < 32 || c in illegalChars) {
                return false to "Name contains invalid character '$c'."
            }
        }
        return true to ""
    }

    fun isPathInsideRoot(rootDir: File, candidate: File): Boolean {
        return try {
            val rootNorm = normalizeDir(rootDir.canonicalPath)
            val candPath = candidate.canonicalPath
            candPath.startsWith(rootNorm) || candPath == rootNorm.trimEnd(File.separatorChar)
        } catch (_: Exception) {
            false
        }
    }

    fun isSameOrSubdirectory(sourceDir: File, destDir: File): Boolean {
        return try {
            val srcNorm = normalizeDir(sourceDir.canonicalPath)
            val dstNorm = normalizeDir(destDir.canonicalPath)
            dstNorm.startsWith(srcNorm)
        } catch (_: Exception) {
            false
        }
    }

    fun areSamePath(a: File, b: File): Boolean {
        return try {
            a.canonicalPath == b.canonicalPath
        } catch (_: Exception) {
            a.absolutePath == b.absolutePath
        }
    }

    fun getUniquePath(desired: File): File {
        if (!desired.exists()) return desired
        val parent = desired.parentFile ?: return desired
        val isDir = desired.isDirectory
        val name = desired.name
        val dot = if (isDir) -1 else name.lastIndexOf('.')
        val stem = if (dot > 0) name.substring(0, dot) else name
        val ext = if (dot > 0) name.substring(dot) else ""
        for (i in 2..9999) {
            val cand = File(parent, "$stem ($i)$ext")
            if (!cand.exists()) return cand
        }
        return File(parent, "$stem (${UUID.randomUUID().toString().take(6)})$ext")
    }

    /**
     * Prevents Zip Slip / path traversal attacks during ZIP extraction.
     */
    fun sanitizeArchiveEntryPath(destRoot: File, entryName: String): File? {
        if (entryName.isEmpty() || entryName.contains('\u0000')) return null
        val normalized = entryName.replace('\\', '/')
        if (normalized.startsWith('/')) return null
        if (normalized.length >= 2 && normalized[0].isLetter() && normalized[1] == ':') return null
        val parts = normalized.split('/').filter { it.isNotEmpty() }
        if (parts.isEmpty() || parts.any { it == ".." }) return null
        val target = File(destRoot, parts.joinToString(File.separator))
        return if (isPathInsideRoot(destRoot, target)) target else null
    }

    fun buildBreadcrumbs(path: String, storageRoot: String): List<Breadcrumb> {
        if (path == AppBrand.HOME_URI) {
            return listOf(Breadcrumb("Home", AppBrand.HOME_URI, true))
        }
        val clean = path.trimEnd('/')
        if (clean.isEmpty()) return listOf(Breadcrumb("/", "/", true))
        val cleanRoot = storageRoot.trimEnd('/')
        if (cleanRoot.isNotEmpty() && (clean == cleanRoot || clean.startsWith("$cleanRoot/"))) {
            val rel = clean.removePrefix(cleanRoot).trimStart('/')
            val parts = if (rel.isEmpty()) emptyList() else rel.split('/').filter { it.isNotEmpty() }
            val result = mutableListOf(Breadcrumb("Storage", cleanRoot, parts.isEmpty()))
            var acc = cleanRoot
            parts.forEachIndexed { i, p ->
                acc = "$acc/$p"
                result.add(Breadcrumb(p, acc, i == parts.lastIndex))
            }
            return result
        }
        val parts = clean.trimStart('/').split('/').filter { it.isNotEmpty() }
        val result = mutableListOf(Breadcrumb("/", "/", parts.isEmpty()))
        var acc = ""
        parts.forEachIndexed { i, p ->
            acc = "$acc/$p"
            result.add(Breadcrumb(p, acc, i == parts.lastIndex))
        }
        return result
    }

    private fun normalizeDir(path: String): String {
        val trimmed = path.trimEnd(File.separatorChar)
        return trimmed + File.separatorChar
    }
}
