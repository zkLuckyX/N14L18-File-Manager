package com.n14l18.filemanager.core

import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.UUID

enum class ViewMode { LIST, GRID }
enum class SortColumn { NAME, TYPE, SIZE, DATE }
enum class SortOrder { ASC, DESC }
enum class ThemeMode { SYSTEM, LIGHT, DARK }
enum class ItemFilter { ALL, FILES_ONLY, FOLDERS_ONLY }
enum class ConflictChoice { REPLACE, SKIP, KEEP_BOTH, CANCEL }
enum class UndoKind { RENAME, MOVE, BATCH_RENAME, TRASH }

data class ConflictRequest(
    val sourcePath: String,
    val destPath: String,
    val isDirectory: Boolean,
    val sourceSize: Long,
    val sourceModified: Long,
    val destSize: Long,
    val destModified: Long,
    val suggestedUniquePath: String
)

data class ConflictResponse(val choice: ConflictChoice, val applyToAll: Boolean)

data class AccentPreset(
    val name: String,
    val primaryHex: String,
    val darkHex: String,
    val softDarkHex: String,
    val softLightHex: String
)

object AppBrand {
    const val NAME = "N14L18"
    const val DESCRIPTION = "File Manager"
    const val VERSION = "1.0.0"
    const val HOME_URI = "n14l18://home"
    const val COPY_BUFFER_BYTES = 1024 * 1024
    const val MAX_TEXT_PREVIEW_BYTES = 2 * 1024 * 1024
    const val MAX_CONTENT_SEARCH_BYTES = 10 * 1024 * 1024L
    const val MAX_LOG_TOTAL_BYTES = 5 * 1024 * 1024L
    const val MAX_UNDO_ITEMS = 40

    val ACCENT_PRESETS = listOf(
        AccentPreset("Steel Blue", "#2563EB", "#3B82F6", "#243A5E", "#DBEAFE"),
        AccentPreset("Teal", "#0D9488", "#14B8A6", "#164340", "#CCFBF1"),
        AccentPreset("Emerald", "#059669", "#10B981", "#133D30", "#D1FAE5"),
        AccentPreset("Amber", "#B45309", "#D97706", "#453013", "#FEF3C7"),
        AccentPreset("Slate Rose", "#BE123C", "#E11D48", "#4A1C2A", "#FFE4E6"),
        AccentPreset("Graphite", "#475569", "#64748B", "#2C333D", "#E2E8F0")
    )

    val TEXT_EXTENSIONS = setOf(
        "txt", "md", "log", "csv", "tsv", "json", "xml", "yaml", "yml",
        "ini", "cfg", "conf", "toml", "kt", "java", "cs", "js", "ts",
        "css", "html", "htm", "sql", "py", "sh", "c", "cpp", "h", "hpp",
        "go", "rs", "rb", "php", "svg", "gradle", "properties", "gitignore"
    )

    val IMAGE_EXTENSIONS = setOf("png", "jpg", "jpeg", "bmp", "gif", "webp", "ico")
    val AUDIO_EXTENSIONS = setOf("mp3", "wav", "flac", "m4a", "aac", "ogg", "wma", "opus")
    val VIDEO_EXTENSIONS = setOf("mp4", "mkv", "avi", "mov", "wmv", "webm", "3gp")

    fun accentByName(name: String): AccentPreset =
        ACCENT_PRESETS.firstOrNull { it.name.equals(name, ignoreCase = true) } ?: ACCENT_PRESETS.first()
}

data class FileEntry(
    val name: String,
    val path: String,
    val isDirectory: Boolean,
    val size: Long,
    val lastModified: Long,
    val isHidden: Boolean,
    val extension: String,
    val isReadOnly: Boolean,
    val isSymlink: Boolean
) {
    fun displayName(showExtensions: Boolean): String {
        if (isDirectory || showExtensions || extension.isEmpty()) return name
        if (name.startsWith('.') && name.lastIndexOf('.') == 0) return name
        val dot = name.lastIndexOf('.')
        return if (dot > 0) name.substring(0, dot) else name
    }

    val isZip: Boolean get() = !isDirectory && extension.equals("zip", ignoreCase = true)
    val isImage: Boolean get() = !isDirectory && extension.lowercase(Locale.ROOT) in AppBrand.IMAGE_EXTENSIONS
    val typeLabel: String get() = if (isDirectory) "Folder" else describeExtension(extension)
    val formattedSize: String get() = if (isDirectory) "" else ByteSizeFormatter.format(size)
    val formattedDate: String get() = formatDate(lastModified)

    companion object {
        private val fmt = ThreadLocal.withInitial { SimpleDateFormat("yyyy-MM-dd HH:mm", Locale.getDefault()) }

        fun fromFile(file: File): FileEntry {
            val isDir = file.isDirectory
            val name = file.name.ifEmpty { file.path }
            val ext = if (isDir) "" else name.substringAfterLast('.', missingDelimiterValue = "")
            val isLink = try {
                val canonical = file.canonicalFile
                val parentCanonical = file.parentFile?.canonicalFile
                parentCanonical != null && File(parentCanonical, file.name).path != canonical.path
            } catch (_: Exception) {
                false
            }
            return FileEntry(
                name = name,
                path = file.absolutePath,
                isDirectory = isDir,
                size = if (isDir) 0L else file.length(),
                lastModified = file.lastModified(),
                isHidden = file.isHidden || name.startsWith('.'),
                extension = ext,
                isReadOnly = !file.canWrite(),
                isSymlink = isLink
            )
        }

        fun formatDate(millis: Long): String {
            if (millis <= 0L) return ""
            return fmt.get()?.format(Date(millis)) ?: ""
        }

        fun describeExtension(ext: String): String = when (ext.lowercase(Locale.ROOT)) {
            "" -> "File"
            "txt" -> "Text Document"
            "md" -> "Markdown"
            "pdf" -> "PDF Document"
            "zip" -> "ZIP Archive"
            "7z" -> "7-Zip Archive"
            "rar" -> "RAR Archive"
            "png", "jpg", "jpeg", "webp", "gif", "bmp" -> "${ext.uppercase(Locale.ROOT)} Image"
            "mp3", "wav", "flac", "m4a", "ogg", "aac" -> "Audio File"
            "mp4", "mkv", "avi", "mov", "webm" -> "Video File"
            "apk" -> "Android Package"
            "doc", "docx" -> "Word Document"
            "xls", "xlsx", "csv" -> "Spreadsheet"
            "json", "xml", "kt", "java", "py", "js", "html", "css" -> "${ext.uppercase(Locale.ROOT)} Source"
            else -> "${ext.uppercase(Locale.ROOT)} File"
        }
    }
}

data class Breadcrumb(val label: String, val targetPath: String, val isLast: Boolean)

data class Bookmark(
    val id: String = UUID.randomUUID().toString(),
    val label: String,
    val path: String,
    val order: Int = 0
) {
    val isAvailable: Boolean get() = path == AppBrand.HOME_URI || File(path).exists()
}

data class TrashEntry(
    val id: String = UUID.randomUUID().toString(),
    val originalPath: String,
    val trashPath: String,
    val name: String,
    val isDirectory: Boolean,
    val size: Long,
    val deletedAt: Long
)

data class OperationError(val path: String, val message: String)

data class OperationResult(
    val succeeded: Int,
    val skipped: Int,
    val cancelled: Boolean,
    val errors: List<OperationError>,
    val targetPaths: List<String> = emptyList(),
    val movedPairs: List<Pair<String, String>> = emptyList(),
    val summary: String
)

data class SearchOptions(
    val rootPath: String,
    val query: String = "",
    val extensionFilter: String = "",
    val itemFilter: ItemFilter = ItemFilter.ALL,
    val minSizeBytes: Long? = null,
    val maxSizeBytes: Long? = null,
    val includeHidden: Boolean = false,
    val searchContents: Boolean = false,
    val followSymlinks: Boolean = false,
    val maxResults: Int = 5000
)

data class SearchResult(
    val entry: FileEntry,
    val folderPath: String,
    val matchSnippet: String? = null
)

data class SearchProgress(
    val scannedItems: Int,
    val scannedDirs: Int,
    val matches: Int,
    val skippedDirs: Int,
    val done: Boolean = false,
    val cancelled: Boolean = false
)

data class DuplicateEntry(
    val path: String,
    val name: String,
    val folderPath: String,
    val size: Long,
    val modified: Long,
    var selectedForRemoval: Boolean = false
)

data class DuplicateGroup(
    val hashHex: String,
    val size: Long,
    val files: MutableList<DuplicateEntry>
) {
    val wastedBytes: Long get() = size * (files.size - 1).coerceAtLeast(0)
}

data class FolderSizeNode(
    val name: String,
    val path: String,
    val isDirectory: Boolean,
    val sizeBytes: Long,
    val fileCount: Int,
    val folderCount: Int,
    val percentOfParent: Double,
    val children: List<FolderSizeNode> = emptyList()
)

data class BatchRenameOptions(
    val prefix: String = "",
    val suffix: String = "",
    val findText: String = "",
    val replaceText: String = "",
    val caseSensitive: Boolean = false,
    val applyToExtension: Boolean = false,
    val useNumbering: Boolean = false,
    val pattern: String = "{name}_{num}",
    val startNumber: Int = 1,
    val step: Int = 1,
    val padding: Int = 2
)

data class BatchRenamePreview(
    val originalPath: String,
    val originalName: String,
    val proposedName: String,
    val proposedPath: String,
    val isDirectory: Boolean,
    val error: String = ""
) {
    val hasChange: Boolean get() = originalName != proposedName
    val hasError: Boolean get() = error.isNotEmpty()
}

data class UndoRecord(
    val kind: UndoKind,
    val description: String,
    val pairs: List<Pair<String, String>>
)

data class AppSettings(
    var themeMode: ThemeMode = ThemeMode.SYSTEM,
    var accentName: String = "Steel Blue",
    var viewMode: ViewMode = ViewMode.LIST,
    var sortColumn: SortColumn = SortColumn.NAME,
    var sortOrder: SortOrder = SortOrder.ASC,
    var foldersFirst: Boolean = true,
    var showHiddenFiles: Boolean = false,
    var showFileExtensions: Boolean = true,
    var confirmTrashDelete: Boolean = true,
    var confirmPermanentDelete: Boolean = true,
    var followSymlinks: Boolean = false,
    var trackRecentFolders: Boolean = true
)

class TabState(
    var currentPath: String,
    val backStack: ArrayDeque<String> = ArrayDeque(),
    val forwardStack: ArrayDeque<String> = ArrayDeque()
) {
    val title: String
        get() = when {
            currentPath == AppBrand.HOME_URI -> "Home"
            currentPath == "/" -> "/"
            else -> File(currentPath).name.ifEmpty { currentPath }
        }
}
