package com.n14l18.filemanager

import com.n14l18.filemanager.core.*
import org.junit.Assert.*
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.io.File
import java.io.FileOutputStream
import java.util.concurrent.atomic.AtomicBoolean
import java.util.zip.ZipEntry
import java.util.zip.ZipOutputStream

class CoreEngineTest {

    @get:Rule
    val tempFolder = TemporaryFolder()

    @Test
    fun pathValidator_validatesNamesAndBlocksZipSlip() {
        assertTrue(PathValidator.validateName("notes_2026.txt").first)
        assertFalse(PathValidator.validateName("").first)
        assertFalse(PathValidator.validateName("..").first)
        assertFalse(PathValidator.validateName("bad/name.txt").first)
        assertFalse(PathValidator.validateName("bad:name").first)

        val root = tempFolder.newFolder("extract")
        assertNull(PathValidator.sanitizeArchiveEntryPath(root, "../evil.txt"))
        assertNull(PathValidator.sanitizeArchiveEntryPath(root, "..\\..\\evil.txt"))
        assertNull(PathValidator.sanitizeArchiveEntryPath(root, "/etc/passwd"))
        assertNull(PathValidator.sanitizeArchiveEntryPath(root, "C:\\evil.exe"))
        assertNull(PathValidator.sanitizeArchiveEntryPath(root, "a\u0000b.txt"))

        val safe = PathValidator.sanitizeArchiveEntryPath(root, "sub/ok.txt")
        assertNotNull(safe)
        assertTrue(PathValidator.isPathInsideRoot(root, safe!!))
    }

    @Test
    fun byteSizeFormatter_formatsReadableUnits() {
        assertEquals("0 B", ByteSizeFormatter.format(0))
        assertEquals("512 B", ByteSizeFormatter.format(512))
        assertEquals("1.00 KB", ByteSizeFormatter.format(1024))
        assertEquals("1.00 MB", ByteSizeFormatter.format(1024 * 1024))
    }

    @Test
    fun fileOperations_copyMoveConflictsRenameCreateAndDelete() {
        val root = tempFolder.root
        val srcDir = File(root, "src").apply { mkdirs() }
        val dstDir = File(root, "dst").apply { mkdirs() }
        val f1 = File(srcDir, "hello.txt").apply { writeText("NEW_DATA") }
        File(dstDir, "hello.txt").writeText("OLD_DATA")

        val ops = FileOperationManager()

        // KeepBoth
        val rKeep = ops.copyOrMove(listOf(f1), dstDir, false, false, AtomicBoolean(false),
            conflictResolver = { ConflictResponse(ConflictChoice.KEEP_BOTH, false) }, onProgress = { _, _, _ -> })
        assertEquals(1, rKeep.succeeded)
        assertEquals("OLD_DATA", File(dstDir, "hello.txt").readText())
        assertEquals("NEW_DATA", File(dstDir, "hello (2).txt").readText())

        // Skip
        val rSkip = ops.copyOrMove(listOf(f1), dstDir, false, false, AtomicBoolean(false),
            conflictResolver = { ConflictResponse(ConflictChoice.SKIP, true) }, onProgress = { _, _, _ -> })
        assertEquals(1, rSkip.skipped)
        assertEquals("OLD_DATA", File(dstDir, "hello.txt").readText())

        // Replace
        ops.copyOrMove(listOf(f1), dstDir, false, false, AtomicBoolean(false),
            conflictResolver = { ConflictResponse(ConflictChoice.REPLACE, false) }, onProgress = { _, _, _ -> })
        assertEquals("NEW_DATA", File(dstDir, "hello.txt").readText())

        // Block self copy into subfolder
        val sub = File(srcDir, "sub").apply { mkdirs() }
        val rSelf = ops.copyOrMove(listOf(srcDir), sub, false, false, AtomicBoolean(false),
            conflictResolver = { ConflictResponse(ConflictChoice.SKIP, false) }, onProgress = { _, _, _ -> })
        assertEquals(1, rSelf.errors.size)

        // Create & Rename & Delete
        assertEquals(1, ops.createFolder(root, "NewDir").succeeded)
        val newFileRes = ops.createTextFile(root, "note.txt")
        assertEquals(1, newFileRes.succeeded)
        val ren = ops.rename(File(newFileRes.targetPaths.first()), "renamed.txt")
        assertEquals(1, ren.succeeded)
        assertTrue(File(root, "renamed.txt").exists())
        assertEquals(1, ops.permanentDelete(listOf(File(root, "renamed.txt"))).succeeded)
    }

    @Test
    fun searchEngine_filtersByNameExtensionSizeAndContent() {
        val root = tempFolder.newFolder("search")
        File(root, "alpha.txt").writeText("secret budget 2026")
        val sub = File(root, "sub").apply { mkdirs() }
        File(sub, "big.log").writeText("A".repeat(4096))
        File(sub, "fake.txt").writeBytes(byteArrayOf(0, 1, 2, 3, 'b'.code.toByte()))

        val engine = SearchEngine()
        val byExt = mutableListOf<SearchResult>()
        engine.search(SearchOptions(root.absolutePath, extensionFilter = "log"), AtomicBoolean(false), { byExt.add(it) })
        assertEquals(1, byExt.size)
        assertEquals("big.log", byExt[0].entry.name)

        val bySize = mutableListOf<SearchResult>()
        engine.search(SearchOptions(root.absolutePath, minSizeBytes = 2000), AtomicBoolean(false), { bySize.add(it) })
        assertEquals(1, bySize.size) // directories skipped when size filter set
        assertEquals("big.log", bySize[0].entry.name)

        val byContent = mutableListOf<SearchResult>()
        engine.search(SearchOptions(root.absolutePath, query = "budget", searchContents = true), AtomicBoolean(false), { byContent.add(it) })
        assertEquals(1, byContent.size)
        assertEquals("alpha.txt", byContent[0].entry.name)
        assertNotNull(byContent[0].matchSnippet)
    }

    @Test
    fun archiveManager_createExtractAndBlockZipSlip() {
        val root = tempFolder.newFolder("arch")
        val pack = File(root, "pack").apply { mkdirs() }
        File(pack, "a.txt").writeText("hello")
        File(pack, "nested").apply { mkdirs() }.let { File(it, "b.txt").writeText("world") }

        val zipFile = File(root, "test.zip")
        val mgr = ArchiveManager()
        val cRes = mgr.createZip(listOf(pack), zipFile)
        assertEquals(2, cRes.succeeded)
        assertEquals(2, mgr.listZipEntries(zipFile).size)

        val outDir = File(root, "out")
        val eRes = mgr.extractZip(zipFile, outDir, conflictResolver = { ConflictResponse(ConflictChoice.SKIP, false) })
        assertEquals(2, eRes.succeeded)
        assertEquals("world", File(outDir, "pack/nested/b.txt").readText())

        // Malicious Zip Slip archive
        val evil = File(root, "evil.zip")
        ZipOutputStream(FileOutputStream(evil)).use { zos ->
            zos.putNextEntry(ZipEntry("../../escaped.txt"))
            zos.write("bad".toByteArray())
            zos.closeEntry()
        }
        val safeOut = File(root, "safe_out")
        val evilRes = mgr.extractZip(evil, safeOut, conflictResolver = { ConflictResponse(ConflictChoice.REPLACE, false) })
        assertTrue(evilRes.errors.isNotEmpty())
        assertFalse(File(root, "escaped.txt").exists())
    }

    @Test
    fun duplicateFinderAndFolderSize_workAccurately() {
        val root = tempFolder.newFolder("tools")
        File(root, "d1.bin").writeText("EXACT_DUPLICATE_PAYLOAD")
        File(root, "sub").apply { mkdirs() }.let {
            File(it, "d2.bin").writeText("EXACT_DUPLICATE_PAYLOAD")
            File(it, "diff.bin").writeText("OTHERXX_DUPLICATE_PAYLOAD")
        }

        val groups = DuplicateFinder().findDuplicates(root)
        assertEquals(1, groups.size)
        assertEquals(2, groups[0].files.size)
        assertTrue(groups[0].files.none { it.selectedForRemoval })

        val (totalBytes, fileCount, folderCount) = FolderSizeAnalyzer().calculateStats(root)
        assertEquals(3, fileCount)
        assertEquals(1, folderCount)
        assertEquals(23L * 2 + 25L, totalBytes)
    }

    @Test
    fun batchRename_detectsCollisionsAndSwapsSafely() {
        val root = tempFolder.newFolder("batch")
        val f1 = File(root, "a.txt").apply { writeText("1") }
        val f2 = File(root, "b.txt").apply { writeText("2") }
        val entries = listOf(FileEntry.fromFile(f1), FileEntry.fromFile(f2))

        val engine = BatchRenameEngine()
        val bad = engine.buildPreview(entries, BatchRenameOptions(findText = "a", replaceText = "b"))
        assertTrue(bad.any { it.hasError })

        val swap = listOf(
            BatchRenamePreview(f1.absolutePath, "a.txt", "b.txt", File(root, "b.txt").absolutePath, false),
            BatchRenamePreview(f2.absolutePath, "b.txt", "a.txt", File(root, "a.txt").absolutePath, false)
        )
        assertEquals(2, engine.apply(swap).succeeded)
        assertEquals("2", File(root, "a.txt").readText())
        assertEquals("1", File(root, "b.txt").readText())
    }

    @Test
    fun trashAndUndo_restoreAndPreviewSafely() {
        val root = tempFolder.newFolder("trash_test")
        val trashDir = File(root, ".trash")
        val trash = TrashManager(trashDir)
        val file = File(root, "doc.txt").apply { writeText("keep me") }

        val delRes = trash.moveToTrash(listOf(file))
        assertEquals(1, delRes.succeeded)
        assertFalse(file.exists())

        val undo = UndoManager()
        undo.record(UndoRecord(UndoKind.TRASH, "Delete doc.txt", delRes.movedPairs))
        assertTrue(undo.undo(trash).first)
        assertTrue(file.exists())

        val preview = PreviewLoader.load(file)
        assertTrue(preview is SafePreview.Text)
        val pdfPreview = PreviewLoader.load(File(root, "x.pdf").apply { writeText("%PDF-1.4") })
        assertTrue(pdfPreview is SafePreview.InfoOnly)
    }
}
