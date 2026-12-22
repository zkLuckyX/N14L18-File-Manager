using System.Diagnostics;
using N14L18.Core.Models;
using N14L18.Services;
using Xunit;
using Xunit.Abstractions;

namespace N14L18.Tests;

public sealed class PerformanceTests
{
    private readonly ITestOutputHelper _output;

    public PerformanceTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task LargeFolder_5000Files_ListsQuickly()
    {
        using var tmp = new TempDirFixture();
        string bigDir = tmp.CreateSubDir("5k_files");
        for (int i = 0; i < 5000; i++)
        {
            using var fs = File.Create(Path.Combine(bigDir, $"item_{i:D5}.txt"));
        }

        var svc = new FileSystemService();
        var sw = Stopwatch.StartNew();
        var items = await svc.ListDirectoryAsync(bigDir, includeHidden: false, includeSystem: false, showExtensions: true);
        sw.Stop();

        _output.WriteLine($"PERF_LARGE_FOLDER: Listed {items.Count} files in {sw.ElapsedMilliseconds} ms");
        Assert.Equal(5000, items.Count);
        Assert.True(sw.ElapsedMilliseconds < 10_000, $"Expected fast listing, took {sw.ElapsedMilliseconds} ms");
    }

    [Fact]
    public async Task LargeFileCopy_100MB_StreamsWithoutExcessiveRamGrowth()
    {
        using var tmp = new TempDirFixture();
        string src = Path.Combine(tmp.Root, "100mb.bin");
        byte[] pattern = new byte[1024 * 1024];
        Random.Shared.NextBytes(pattern);
        await using (var fs = File.Create(src))
        {
            for (int i = 0; i < 100; i++) await fs.WriteAsync(pattern);
        }
        string dst = tmp.CreateSubDir("dst");

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long memBefore = GC.GetTotalMemory(forceFullCollection: true);

        var svc = new FileOperationService();
        var prog = new FileOperationProgress { Kind = FileOperationKind.Copy, Title = "100MB Copy" };
        var sw = Stopwatch.StartNew();
        var res = await svc.CopyAsync([src], dst, _ => Task.FromResult(new FileConflictResponse(ConflictResolution.Skip, false)), prog);
        sw.Stop();

        long memAfter = GC.GetTotalMemory(forceFullCollection: false);
        long deltaMb = Math.Max(0, memAfter - memBefore) / (1024 * 1024);

        _output.WriteLine($"PERF_LARGE_COPY: Copied 100 MB in {sw.ElapsedMilliseconds} ms; managed heap delta = {deltaMb} MB");
        Assert.Equal(FileOperationStatus.Completed, res.Status);
        Assert.Equal(100L * 1024 * 1024, new FileInfo(Path.Combine(dst, "100mb.bin")).Length);
        Assert.True(deltaMb < 50, $"Streaming copy used {deltaMb} MB managed heap delta (expected < 50 MB).");
    }
}
