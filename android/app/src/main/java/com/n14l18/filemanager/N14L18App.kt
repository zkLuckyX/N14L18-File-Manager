package com.n14l18.filemanager

import android.app.Application
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.util.LruCache
import androidx.appcompat.app.AppCompatDelegate
import com.n14l18.filemanager.core.*
import java.io.File
import java.io.FileOutputStream
import java.security.MessageDigest

class N14L18App : Application() {
    lateinit var logger: AppLogger
    lateinit var settingsStore: SettingsStore
    lateinit var settings: AppSettings
    lateinit var bookmarks: BookmarkStore
    lateinit var recent: RecentStore
    lateinit var fileOps: FileOperationManager
    lateinit var search: SearchEngine
    lateinit var archives: ArchiveManager
    lateinit var duplicates: DuplicateFinder
    lateinit var folderSize: FolderSizeAnalyzer
    lateinit var batchRename: BatchRenameEngine
    lateinit var trash: TrashManager
    lateinit var undo: UndoManager
    lateinit var thumbDir: File
    lateinit var memThumbs: LruCache<String, Bitmap>

    // Clipboard shared across tabs
    var clipboardPaths: List<String> = emptyList()
    var clipboardIsCut: Boolean = false

    override fun onCreate() {
        super.onCreate()
        val dataDir = filesDir
        logger = AppLogger(File(dataDir, "Logs"))
        settingsStore = SettingsStore(File(dataDir, "settings.json"))
        settings = settingsStore.load()
        bookmarks = BookmarkStore(File(dataDir, "bookmarks.json"))
        recent = RecentStore(File(dataDir, "recent.json"))
        fileOps = FileOperationManager(logger)
        search = SearchEngine()
        archives = ArchiveManager()
        duplicates = DuplicateFinder()
        folderSize = FolderSizeAnalyzer()
        batchRename = BatchRenameEngine()
        trash = TrashManager(File(dataDir, "Trash"), fileOps)
        undo = UndoManager()
        thumbDir = File(cacheDir, "ThumbCache")

        val maxKb = (Runtime.getRuntime().maxMemory() / 1024L).toInt()
        memThumbs = object : LruCache<String, Bitmap>((maxKb / 16).coerceAtLeast(2048)) {
            override fun sizeOf(key: String, value: Bitmap): Int = value.byteCount / 1024
        }

        applyThemeMode(settings.themeMode)
        logger.info("${AppBrand.NAME} ${AppBrand.VERSION} started.")
    }

    fun applyThemeMode(mode: ThemeMode) {
        val flag = when (mode) {
            ThemeMode.LIGHT -> AppCompatDelegate.MODE_NIGHT_NO
            ThemeMode.DARK -> AppCompatDelegate.MODE_NIGHT_YES
            ThemeMode.SYSTEM -> AppCompatDelegate.MODE_NIGHT_FOLLOW_SYSTEM
        }
        AppCompatDelegate.setDefaultNightMode(flag)
    }

    fun loadThumbnail(file: File, targetPx: Int = 128): Bitmap? {
        val keyRaw = "${file.absolutePath}|${file.lastModified()}|${file.length()}|$targetPx"
        val key = sha1(keyRaw)
        memThumbs.get(key)?.let { return it }

        val cachedFile = File(thumbDir, "$key.jpg")
        if (cachedFile.exists()) {
            BitmapFactory.decodeFile(cachedFile.absolutePath)?.let {
                memThumbs.put(key, it)
                return it
            }
        }

        return try {
            val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
            BitmapFactory.decodeFile(file.absolutePath, bounds)
            if (bounds.outWidth <= 0 || bounds.outHeight <= 0) return null
            var sample = 1
            while (bounds.outWidth / sample > targetPx * 2 || bounds.outHeight / sample > targetPx * 2) {
                sample *= 2
            }
            val opts = BitmapFactory.Options().apply { inSampleSize = sample }
            val bmp = BitmapFactory.decodeFile(file.absolutePath, opts) ?: return null
            memThumbs.put(key, bmp)
            runCatching {
                thumbDir.mkdirs()
                FileOutputStream(cachedFile).use { bmp.compress(Bitmap.CompressFormat.JPEG, 78, it) }
            }
            bmp
        } catch (_: Exception) {
            null
        }
    }

    fun clearThumbnailCache() {
        memThumbs.evictAll()
        thumbDir.listFiles()?.forEach { it.delete() }
    }

    fun thumbnailCacheSizeBytes(): Long =
        thumbDir.listFiles()?.sumOf { it.length() } ?: 0L

    private fun sha1(input: String): String =
        MessageDigest.getInstance("SHA-1").digest(input.toByteArray()).joinToString("") { "%02x".format(it) }.take(24)
}
