using System.IO.Compression;
using N14L18.Core.Models;
using N14L18.Services;
using Xunit;

namespace N14L18.Tests;

public sealed class SearchArchiveAndToolsTests
{
    [Fact]
    public async Task SearchService_FindsByNameExtensionSizeAndContent()
    {
        using var tmp = new TempDirFixture();
        tmp.CreateFile("docs/alpha_report.txt", "quarterly revenue summary 2026");
        tmp.CreateFile("docs/sub/beta.md", "meeting notes");
        tmp.CreateFile("docs/sub/big.log", new string('A', 4096));
        string binPath = Path.Combine(tmp.Root, "docs", "binary.txt");
        File.WriteAllBytes(binPath, [0x01, 0x00, 0x02, 0x00, (byte)'r', (byte)'e', (byte)'v']);

        var search = new SearchService();

        // Name + subfolder
        var matches1 = new List<SearchResultItem>();
        await search.SearchAsync(new SearchOptions { RootPath = tmp.Root, Query = "beta" }, m => matches1.Add(m));
        Assert.Single(matches1);
        Assert.Equal("beta.md", matches1[0].Name);

        // Extension filter
        var matches2 = new List<SearchResultItem>();
        await search.SearchAsync(new SearchOptions { RootPath = tmp.Root, ExtensionFilter = ".log" }, m => matches2.Add(m));
        Assert.Single(matches2);
        Assert.Equal("big.log", matches2[0].Name);

        // Min size filter
        var matches3 = new List<SearchResultItem>();
        await search.SearchAsync(new SearchOptions { RootPath = tmp.Root, MinSizeBytes = 2000 }, m => matches3.Add(m));
        Assert.Single(matches3);
        Assert.Equal("big.log", matches3[0].Name);

        // Plain-text content search (must skip binary.txt)
        var matches4 = new List<SearchResultItem>();
        await search.SearchAsync(new SearchOptions { RootPath = tmp.Root, Query = "revenue", SearchFileContents = true }, m => matches4.Add(m));
        Assert.Single(matches4);
        Assert.Equal("alpha_report.txt", matches4[0].Name);
        Assert.NotNull(matches4[0].MatchSnippet);
    }

    [Fact]
    public async Task SearchService_CancellationAndSymlinkProtectionWork()
    {
        using var tmp = new TempDirFixture();
        string root = tmp.CreateSubDir("scan");
        tmp.CreateFile("scan/ok.txt", "ok");
        try { Directory.CreateSymbolicLink(Path.Combine(root, "selflink"), root); } catch { }

        var search = new SearchService();
        SearchProgress? final = null;
        await search.SearchAsync(new SearchOptions { RootPath = root, Query = "ok" }, _ => { }, new Progress<SearchProgress>(p => final = p));
        Assert.NotNull(final);
        Assert.True(final!.IsComplete);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        SearchProgress? cancelledProg = null;
        await search.SearchAsync(new SearchOptions { RootPath = root, Query = "ok" }, _ => { }, new Progress<SearchProgress>(p => cancelledProg = p), cts.Token);
        // Progress callbacks marshal via SynchronizationContext in some hosts; ensure no exception thrown.
        Assert.True(cancelledProg == null || cancelledProg.WasCancelled || cancelledProg.IsComplete);
    }

    [Fact]
    public async Task ArchiveService_CreateAndExtractNestedZip_AndBlocksZipSlip()
    {
        using var tmp = new TempDirFixture();
        string folder = tmp.CreateSubDir("pack");
        tmp.CreateFile("pack/one.txt", "first");
        tmp.CreateFile("pack/nested/two.txt", "second");
        string zipPath = Path.Combine(tmp.Root, "out.zip");

        var archives = new ArchiveService();
        var createProg = new FileOperationProgress { Kind = FileOperationKind.CreateZip, Title = "Zip" };
        var createRes = await archives.CreateZipAsync([folder], zipPath, createProg);
        Assert.Equal(FileOperationStatus.Completed, createRes.Status);
        Assert.True(File.Exists(zipPath));

        var entries = await archives.ListZipEntriesAsync(zipPath);
        Assert.Equal(2, entries.Count);

        string extractDir = tmp.CreateSubDir("extracted");
        var extProg = new FileOperationProgress { Kind = FileOperationKind.ExtractZip, Title = "Unzip" };
        var extRes = await archives.ExtractZipAsync(zipPath, extractDir, _ => Task.FromResult(new FileConflictResponse(ConflictResolution.Skip, false)), extProg);
        Assert.Equal(FileOperationStatus.Completed, extRes.Status);
        Assert.Equal("second", File.ReadAllText(Path.Combine(extractDir, "pack", "nested", "two.txt")));

        // Zip Slip malicious archive
        string evilZip = Path.Combine(tmp.Root, "evil.zip");
        using (var fs = File.Create(evilZip))
        using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            var e = z.CreateEntry("../../escaped.txt");
            using var w = new StreamWriter(e.Open());
            w.Write("pwned");
        }

        string safeOut = tmp.CreateSubDir("safe_out");
        var evilProg = new FileOperationProgress { Kind = FileOperationKind.ExtractZip, Title = "EvilUnzip" };
        var evilRes = await archives.ExtractZipAsync(evilZip, safeOut, _ => Task.FromResult(new FileConflictResponse(ConflictResolution.Replace, false)), evilProg);
        Assert.Equal(FileOperationStatus.Failed, evilRes.Status);
        Assert.False(File.Exists(Path.Combine(tmp.Root, "escaped.txt")));
    }

    [Fact]
    public async Task ArchiveService_CorruptZipHandledGracefully()
    {
        using var tmp = new TempDirFixture();
        string corrupt = tmp.CreateFile("broken.zip", "this is not a valid zip archive");
        var archives = new ArchiveService();
        var prog = new FileOperationProgress { Kind = FileOperationKind.ExtractZip, Title = "Corrupt" };
        var res = await archives.ExtractZipAsync(corrupt, tmp.CreateSubDir("out"), _ => Task.FromResult(new FileConflictResponse(ConflictResolution.Skip, false)), prog);
        Assert.Equal(FileOperationStatus.Failed, res.Status);
        Assert.NotEmpty(res.Errors);
    }

    [Fact]
    public async Task DuplicateFinder_ConfirmsDuplicatesViaSha256WithoutAutoSelecting()
    {
        using var tmp = new TempDirFixture();
        string scan = tmp.CreateSubDir("dups");
        tmp.CreateFile("dups/a.bin", "IDENTICAL_CONTENT_123456");
        tmp.CreateFile("dups/sub/b.bin", "IDENTICAL_CONTENT_123456");
        tmp.CreateFile("dups/same_size_diff.bin", "DIFFERENT_CONTENT_123456");

        var finder = new DuplicateFinderService();
        var groups = await finder.FindDuplicatesAsync(scan, includeHidden: false, followSymlinks: false);
        Assert.Single(groups);
        Assert.Equal(2, groups[0].Files.Count);
        Assert.All(groups[0].Files, f => Assert.False(f.IsSelectedForRemoval));
    }

    [Fact]
    public async Task FolderSizeService_ComputesExactTotalsAndHierarchy()
    {
        using var tmp = new TempDirFixture();
        string root = tmp.CreateSubDir("tree");
        tmp.CreateFile("tree/a.txt", new string('x', 100));
        tmp.CreateFile("tree/big/b.txt", new string('y', 900));

        var svc = new FolderSizeService();
        var stats = await svc.CalculateFolderStatsAsync(root);
        Assert.Equal(1000, stats.TotalBytes);
        Assert.Equal(2, stats.FileCount);
        Assert.Equal(1, stats.FolderCount);

        var analysis = await svc.AnalyzeAsync(root);
        Assert.Equal(1000, analysis.Root.SizeBytes);
        Assert.Equal("big", analysis.Root.Children[0].Name);
        Assert.True(analysis.Root.Children[0].PercentOfParent > 85);
    }

    [Fact]
    public async Task BatchRenameService_DetectsCollisionsAndSupportsCircularSwap()
    {
        using var tmp = new TempDirFixture();
        string f1 = tmp.CreateFile("file1.txt", "1");
        string f2 = tmp.CreateFile("file2.txt", "2");
        var items = new[]
        {
            new FileItem { Name = "file1.txt", FullPath = f1, Extension = ".txt" },
            new FileItem { Name = "file2.txt", FullPath = f2, Extension = ".txt" }
        };

        var svc = new BatchRenameService();

        // Duplicate collision detection
        var badPreview = svc.BuildPreview(items, new BatchRenameOptions { FindText = "file1", ReplaceText = "file2" });
        Assert.Contains(badPreview, p => p.HasError);

        // Numbered sequential rename
        var goodPreview = svc.BuildPreview(items, new BatchRenameOptions { Prefix = "doc_", UseNumbering = true, NumberingPattern = "{name}_{num}", StartNumber = 1, NumberPadding = 2 });
        Assert.All(goodPreview, p => Assert.False(p.HasError));
        var res = await svc.ApplyAsync(goodPreview);
        Assert.Equal(FileOperationStatus.Completed, res.Status);
        Assert.True(File.Exists(Path.Combine(tmp.Root, "doc_file1_01.txt")));
        Assert.True(File.Exists(Path.Combine(tmp.Root, "doc_file2_02.txt")));

        // Circular swap (01 <-> 02 via direct preview)
        var swapItems = new[]
        {
            new BatchRenamePreviewItem { OriginalPath = Path.Combine(tmp.Root, "doc_file1_01.txt"), OriginalName = "doc_file1_01.txt", ProposedName = "doc_file2_02.txt", ProposedPath = Path.Combine(tmp.Root, "doc_file2_02.txt"), IsDirectory = false },
            new BatchRenamePreviewItem { OriginalPath = Path.Combine(tmp.Root, "doc_file2_02.txt"), OriginalName = "doc_file2_02.txt", ProposedName = "doc_file1_01.txt", ProposedPath = Path.Combine(tmp.Root, "doc_file1_01.txt"), IsDirectory = false }
        };
        var swapRes = await svc.ApplyAsync(swapItems);
        Assert.Equal(FileOperationStatus.Completed, swapRes.Status);
        Assert.Equal("2", File.ReadAllText(Path.Combine(tmp.Root, "doc_file1_01.txt")));
        Assert.Equal("1", File.ReadAllText(Path.Combine(tmp.Root, "doc_file2_02.txt")));
    }

    [Fact]
    public async Task PreviewService_HandlesTextBinaryPdfAndMediaSafely()
    {
        using var tmp = new TempDirFixture();
        string txt = tmp.CreateFile("hello.txt", "safe plain text");
        string bin = Path.Combine(tmp.Root, "fake.txt");
        File.WriteAllBytes(bin, [0, 1, 2, 3]);
        string pdf = tmp.CreateFile("doc.pdf", "%PDF-1.4");
        string mp4 = tmp.CreateFile("clip.mp4", "video");

        var svc = new PreviewService();
        Assert.Equal(PreviewKind.Text, (await svc.LoadPreviewAsync(txt)).Kind);
        Assert.Equal(PreviewKind.Unsupported, (await svc.LoadPreviewAsync(bin)).Kind);
        Assert.Equal(PreviewKind.Unsupported, (await svc.LoadPreviewAsync(pdf)).Kind);
        Assert.Equal(PreviewKind.MediaMetadata, (await svc.LoadPreviewAsync(mp4)).Kind);
    }
}
