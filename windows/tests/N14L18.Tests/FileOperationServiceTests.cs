using N14L18.Core.Models;
using N14L18.Services;
using Xunit;

namespace N14L18.Tests;

public sealed class FileOperationServiceTests
{
    [Fact]
    public async Task CopyAsync_CopiesNestedFolderPreservingContentAndCompletesAt100Percent()
    {
        using var tmp = new TempDirFixture();
        string srcDir = tmp.CreateSubDir("src");
        tmp.CreateFile("src/a.txt", "hello world");
        tmp.CreateFile("src/sub/b.txt", "nested data");
        string dstDir = tmp.CreateSubDir("dst");

        var svc = new FileOperationService();
        var progress = new FileOperationProgress { Kind = FileOperationKind.Copy, Title = "Copy" };
        var res = await svc.CopyAsync([srcDir], dstDir, _ => Task.FromResult(new FileConflictResponse(ConflictResolution.Skip, false)), progress);

        Assert.Equal(FileOperationStatus.Completed, res.Status);
        Assert.Equal(100.0, progress.PercentComplete);
        Assert.Equal("hello world", File.ReadAllText(Path.Combine(dstDir, "src", "a.txt")));
        Assert.Equal("nested data", File.ReadAllText(Path.Combine(dstDir, "src", "sub", "b.txt")));
    }

    [Fact]
    public async Task CopyAsync_Conflicts_RespectReplaceSkipKeepBothAndApplyToAll()
    {
        using var tmp = new TempDirFixture();
        string src = tmp.CreateFile("src/dup.txt", "NEW");
        string src2 = tmp.CreateFile("src/dup2.txt", "NEW2");
        string dstDir = tmp.CreateSubDir("dst");
        tmp.CreateFile("dst/dup.txt", "OLD");
        tmp.CreateFile("dst/dup2.txt", "OLD2");

        var svc = new FileOperationService();

        // KeepBoth
        var p1 = new FileOperationProgress { Kind = FileOperationKind.Copy, Title = "KeepBoth" };
        var r1 = await svc.CopyAsync([src], dstDir, _ => Task.FromResult(new FileConflictResponse(ConflictResolution.KeepBoth, false)), p1);
        Assert.Equal(FileOperationStatus.Completed, r1.Status);
        Assert.Equal("OLD", File.ReadAllText(Path.Combine(dstDir, "dup.txt")));
        Assert.Equal("NEW", File.ReadAllText(Path.Combine(dstDir, "dup (2).txt")));

        // Skip with ApplyToAll
        int prompts = 0;
        var p2 = new FileOperationProgress { Kind = FileOperationKind.Copy, Title = "SkipAll" };
        var r2 = await svc.CopyAsync([src, src2], dstDir, _ =>
        {
            prompts++;
            return Task.FromResult(new FileConflictResponse(ConflictResolution.Skip, true));
        }, p2);
        Assert.Equal(1, prompts);
        Assert.Equal(2, r2.SkippedCount);
        Assert.Equal("OLD", File.ReadAllText(Path.Combine(dstDir, "dup.txt")));

        // Replace
        var p3 = new FileOperationProgress { Kind = FileOperationKind.Copy, Title = "Replace" };
        await svc.CopyAsync([src], dstDir, _ => Task.FromResult(new FileConflictResponse(ConflictResolution.Replace, false)), p3);
        Assert.Equal("NEW", File.ReadAllText(Path.Combine(dstDir, "dup.txt")));
    }

    [Fact]
    public async Task CopyAsync_BlocksCopyingFolderIntoItsOwnSubfolder()
    {
        using var tmp = new TempDirFixture();
        string parent = tmp.CreateSubDir("parent");
        string child = tmp.CreateSubDir("parent", "child");
        tmp.CreateFile("parent/file.txt", "x");

        var svc = new FileOperationService();
        var prog = new FileOperationProgress { Kind = FileOperationKind.Copy, Title = "SelfCopy" };
        var res = await svc.CopyAsync([parent], child, _ => Task.FromResult(new FileConflictResponse(ConflictResolution.Skip, false)), prog);

        Assert.Equal(FileOperationStatus.Failed, res.Status);
        Assert.Single(res.Errors);
    }

    [Fact]
    public async Task MoveAsync_SameVolumeMovesFileAndFolderCleanly()
    {
        using var tmp = new TempDirFixture();
        string srcFile = tmp.CreateFile("a/doc.txt", "move me");
        string srcFolder = tmp.CreateSubDir("a", "folder");
        tmp.CreateFile("a/folder/inside.txt", "inside");
        string dst = tmp.CreateSubDir("b");

        var svc = new FileOperationService();
        var prog = new FileOperationProgress { Kind = FileOperationKind.Move, Title = "Move" };
        var res = await svc.MoveAsync([srcFile, srcFolder], dst, _ => Task.FromResult(new FileConflictResponse(ConflictResolution.Skip, false)), prog);

        Assert.Equal(FileOperationStatus.Completed, res.Status);
        Assert.False(File.Exists(srcFile));
        Assert.False(Directory.Exists(srcFolder));
        Assert.Equal("move me", File.ReadAllText(Path.Combine(dst, "doc.txt")));
        Assert.Equal("inside", File.ReadAllText(Path.Combine(dst, "folder", "inside.txt")));
    }

    [Fact]
    public async Task RenameCreateAndDelete_HandleCollisionsAndErrors()
    {
        using var tmp = new TempDirFixture();
        var svc = new FileOperationService();

        var cf = await svc.CreateFolderAsync(tmp.Root, "Alpha");
        Assert.Equal(FileOperationStatus.Completed, cf.Status);
        var cfDup = await svc.CreateFolderAsync(tmp.Root, "Alpha");
        Assert.Equal(FileOperationStatus.Failed, cfDup.Status);

        var ct = await svc.CreateTextFileAsync(tmp.Root, "note.txt");
        Assert.Equal(FileOperationStatus.Completed, ct.Status);
        string notePath = ct.CreatedOrTargetPaths[0];

        var renBad = await svc.RenameAsync(notePath, "bad:name.txt");
        Assert.Equal(FileOperationStatus.Failed, renBad.Status);

        var renOk = await svc.RenameAsync(notePath, "renamed.txt");
        Assert.Equal(FileOperationStatus.Completed, renOk.Status);
        Assert.True(File.Exists(Path.Combine(tmp.Root, "renamed.txt")));

        // Partial success when one path does not exist
        var prog = new FileOperationProgress { Kind = FileOperationKind.PermanentDelete, Title = "Del" };
        var del = await svc.PermanentDeleteAsync([Path.Combine(tmp.Root, "renamed.txt"), Path.Combine(tmp.Root, "missing.txt")], prog);
        Assert.Equal(FileOperationStatus.CompletedWithErrors, del.Status);
        Assert.Equal(1, del.SucceededCount);
        Assert.Single(del.Errors);
    }

    [Fact]
    public async Task DeleteToRecycleBin_UsesPlatformIntegration()
    {
        using var tmp = new TempDirFixture();
        string file = tmp.CreateFile("trashme.txt", "bye");
        var platform = new FakePlatformService(tmp.Root);
        var svc = new FileOperationService();
        var prog = new FileOperationProgress { Kind = FileOperationKind.DeleteToRecycleBin, Title = "Trash" };

        var res = await svc.DeleteToRecycleBinAsync([file], platform, prog);
        Assert.Equal(FileOperationStatus.Completed, res.Status);
        Assert.Contains(file, platform.RecycledPaths);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public async Task CopyAsync_SymlinkLoop_IsSkippedWithoutInfiniteRecursion()
    {
        using var tmp = new TempDirFixture();
        string src = tmp.CreateSubDir("src");
        string dst = tmp.CreateSubDir("dst");
        tmp.CreateFile("src/real.txt", "ok");
        string linkPath = Path.Combine(src, "loop");
        try
        {
            Directory.CreateSymbolicLink(linkPath, src);
        }
        catch
        {
            // Skip if environment disallows symlink creation
            return;
        }

        var svc = new FileOperationService();
        var prog = new FileOperationProgress { Kind = FileOperationKind.Copy, Title = "Symlink" };
        var res = await svc.CopyAsync([src], dst, _ => Task.FromResult(new FileConflictResponse(ConflictResolution.Skip, false)), prog, followSymlinks: false);

        Assert.True(File.Exists(Path.Combine(dst, "src", "real.txt")));
        Assert.False(Directory.Exists(Path.Combine(dst, "src", "loop")));
        Assert.True(res.SkippedCount >= 1);
    }

    [Fact]
    public async Task CopyAsync_Cancellation_ReportsCancelledWithoutFalse100Percent()
    {
        using var tmp = new TempDirFixture();
        string src = Path.Combine(tmp.Root, "big.bin");
        byte[] chunk = new byte[1024 * 1024];
        await using (var fs = File.Create(src))
        {
            for (int i = 0; i < 40; i++) await fs.WriteAsync(chunk);
        }
        string dst = tmp.CreateSubDir("dst");

        var svc = new FileOperationService();
        using var cts = new CancellationTokenSource();
        var prog = new FileOperationProgress { Kind = FileOperationKind.Copy, Title = "CancelCopy" };
        cts.Cancel();

        var res = await svc.CopyAsync([src], dst, _ => Task.FromResult(new FileConflictResponse(ConflictResolution.Skip, false)), prog, cancellationToken: cts.Token);
        Assert.True(res.WasCancelled || res.Status == FileOperationStatus.Cancelled);
        Assert.True(prog.PercentComplete < 100.0);
    }
}
