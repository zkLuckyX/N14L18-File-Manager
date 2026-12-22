package com.n14l18.filemanager.core

import java.io.BufferedReader
import java.io.File
import java.io.FileInputStream
import java.io.InputStreamReader
import java.util.Locale
import java.util.concurrent.atomic.AtomicBoolean

class SearchEngine {

    fun search(
        options: SearchOptions,
        cancelled: AtomicBoolean,
        onMatch: (SearchResult) -> Unit,
        onProgress: (SearchProgress) -> Unit = {}
    ): SearchProgress {
        val root = File(options.rootPath)
        if (!root.exists() || !root.isDirectory) {
            return SearchProgress(0, 0, 0, 1, done = true).also(onProgress)
        }

        val query = options.query.trim().lowercase(Locale.ROOT)
        val allowedExts = options.extensionFilter
            .split(',', ';', ' ')
            .map { it.trim().trimStart('*', '.').lowercase(Locale.ROOT) }
            .filter { it.isNotEmpty() }
            .toSet()

        val visited = mutableSetOf<String>()
        val stack = ArrayDeque<File>()
        stack.addLast(root)

        var scannedItems = 0
        var scannedDirs = 0
        var matches = 0
        var skippedDirs = 0
        var wasCancelled = false
        var lastReport = System.currentTimeMillis()

        while (stack.isNotEmpty()) {
            if (cancelled.get()) { wasCancelled = true; break }
            val dir = stack.removeLast()
            val canon = try { dir.canonicalPath } catch (_: Exception) { skippedDirs++; continue }
            if (!visited.add(canon)) continue
            scannedDirs++

            if (scannedDirs > 1 && !options.followSymlinks && FileEntry.fromFile(dir).isSymlink) {
                skippedDirs++
                continue
            }

            val children = try {
                dir.listFiles()
            } catch (_: SecurityException) {
                null
            }
            if (children == null) {
                skippedDirs++
                continue
            }

            for (child in children) {
                if (cancelled.get()) { wasCancelled = true; break }
                scannedItems++
                val entry = FileEntry.fromFile(child)
                if (entry.isHidden && !options.includeHidden) continue

                if (entry.isDirectory) {
                    if (!entry.isSymlink || options.followSymlinks) stack.addLast(child)
                }

                if (options.itemFilter == ItemFilter.FILES_ONLY && entry.isDirectory) continue
                if (options.itemFilter == ItemFilter.FOLDERS_ONLY && !entry.isDirectory) continue

                if (allowedExts.isNotEmpty() && (entry.isDirectory || entry.extension.lowercase(Locale.ROOT) !in allowedExts)) {
                    continue
                }

                if (options.minSizeBytes != null || options.maxSizeBytes != null) {
                    if (entry.isDirectory) continue
                    if (options.minSizeBytes != null && entry.size < options.minSizeBytes) continue
                    if (options.maxSizeBytes != null && entry.size > options.maxSizeBytes) continue
                }

                val nameMatch = query.isEmpty() || entry.name.lowercase(Locale.ROOT).contains(query)
                var snippet: String? = null
                var contentMatch = false

                if (!nameMatch && options.searchContents && !entry.isDirectory && query.isNotEmpty()) {
                    if (entry.size <= AppBrand.MAX_CONTENT_SEARCH_BYTES && entry.extension.lowercase(Locale.ROOT) in AppBrand.TEXT_EXTENSIONS) {
                        snippet = findTextSnippet(child, query, cancelled)
                        contentMatch = snippet != null
                    }
                }

                if (!nameMatch && !contentMatch) continue

                onMatch(SearchResult(entry, child.parent ?: dir.absolutePath, snippet))
                matches++
                if (matches >= options.maxResults) break
            }

            if (matches >= options.maxResults || wasCancelled) break
            val now = System.currentTimeMillis()
            if (now - lastReport >= 120L) {
                lastReport = now
                onProgress(SearchProgress(scannedItems, scannedDirs, matches, skippedDirs))
            }
        }

        return SearchProgress(scannedItems, scannedDirs, matches, skippedDirs, done = true, cancelled = wasCancelled)
            .also(onProgress)
    }

    private fun findTextSnippet(file: File, queryLower: String, cancelled: AtomicBoolean): String? {
        return try {
            FileInputStream(file).use { fis ->
                val probe = ByteArray(1024)
                val n = fis.read(probe)
                if (n > 0 && probe.copyOf(n).any { it == 0.toByte() }) return null
            }
            BufferedReader(InputStreamReader(FileInputStream(file), Charsets.UTF_8)).use { reader ->
                var lineNum = 0
                var line: String?
                while (reader.readLine().also { line = it } != null) {
                    if (cancelled.get()) return null
                    lineNum++
                    val idx = line!!.lowercase(Locale.ROOT).indexOf(queryLower)
                    if (idx >= 0) {
                        val start = (idx - 25).coerceAtLeast(0)
                        val end = (start + 90).coerceAtMost(line!!.length)
                        return "L$lineNum: ${line!!.substring(start, end).trim()}"
                    }
                }
            }
            null
        } catch (_: Exception) {
            null
        }
    }
}
