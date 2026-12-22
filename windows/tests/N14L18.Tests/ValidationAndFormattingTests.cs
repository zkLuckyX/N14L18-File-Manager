using N14L18.Core;
using N14L18.Core.Formatting;
using N14L18.Core.Validation;
using Xunit;

namespace N14L18.Tests;

public sealed class ValidationAndFormattingTests
{
    [Theory]
    [InlineData("report.pdf", true)]
    [InlineData("my folder (2)", true)]
    [InlineData(".gitignore", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(".", false)]
    [InlineData("..", false)]
    [InlineData("CON", false)]
    [InlineData("nul.txt", false)]
    [InlineData("COM1", false)]
    [InlineData("LPT9.log", false)]
    [InlineData("bad:name.txt", false)]
    [InlineData("bad/name.txt", false)]
    [InlineData("bad*name.txt", false)]
    [InlineData("trailing.", false)]
    [InlineData("trailing ", false)]
    public void ValidateFileName_EnforcesWindowsRules(string name, bool expectedValid)
    {
        var (isValid, _) = PathValidator.ValidateFileName(name);
        Assert.Equal(expectedValid, isValid);
    }

    [Fact]
    public void SanitizeArchiveEntryRelativePath_BlocksZipSlip()
    {
        using var tmp = new TempDirFixture();
        Assert.Null(PathValidator.SanitizeArchiveEntryRelativePath(tmp.Root, "../escape.txt"));
        Assert.Null(PathValidator.SanitizeArchiveEntryRelativePath(tmp.Root, @"..\..\Windows\System32\evil.dll"));
        Assert.Null(PathValidator.SanitizeArchiveEntryRelativePath(tmp.Root, "/etc/passwd"));
        Assert.Null(PathValidator.SanitizeArchiveEntryRelativePath(tmp.Root, @"C:\evil.exe"));
        Assert.Null(PathValidator.SanitizeArchiveEntryRelativePath(tmp.Root, "sub/bad\0name.txt"));

        string? safe = PathValidator.SanitizeArchiveEntryRelativePath(tmp.Root, "sub/nested/ok.txt");
        Assert.NotNull(safe);
        Assert.True(PathValidator.IsPathInsideRoot(tmp.Root, safe!));
    }

    [Fact]
    public void GetUniqueDestinationPath_AppendsIncrementingCounter()
    {
        using var tmp = new TempDirFixture();
        string original = tmp.CreateFile("notes.txt", "1");
        string copy2 = PathValidator.GetUniqueDestinationPath(original);
        Assert.EndsWith("notes (2).txt", copy2);
        File.WriteAllText(copy2, "2");
        string copy3 = PathValidator.GetUniqueDestinationPath(original);
        Assert.EndsWith("notes (3).txt", copy3);
    }

    [Fact]
    public void BuildBreadcrumbs_HandlesDriveUncAndVirtualPaths()
    {
        var driveCrumbs = PathValidator.BuildBreadcrumbs(@"C:\Users\Alex\Docs");
        Assert.Equal(4, driveCrumbs.Count);
        Assert.Equal(@"C:\", driveCrumbs[0].TargetPath);
        Assert.True(driveCrumbs[^1].IsLast);

        var uncCrumbs = PathValidator.BuildBreadcrumbs(@"\\server\share\projects\alpha");
        Assert.Equal(3, uncCrumbs.Count);
        Assert.Equal(@"\\server\share", uncCrumbs[0].Label);
        Assert.Equal(@"\\server\share\projects\alpha", uncCrumbs[^1].TargetPath);

        Assert.Equal("Home", PathValidator.BuildBreadcrumbs(AppConstants.HomeUri)[0].Label);
        Assert.Equal("This PC", PathValidator.BuildBreadcrumbs(AppConstants.ThisPcUri)[0].Label);
    }

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(512, "512 B")]
    [InlineData(1024, "1.00 KB")]
    [InlineData(1024 * 1024, "1.00 MB")]
    [InlineData(5L * 1024 * 1024 * 1024, "5.00 GB")]
    public void ByteSizeFormatter_FormatsHumanReadableUnits(long bytes, string expected)
    {
        Assert.Equal(expected, ByteSizeFormatter.Format(bytes));
    }
}
