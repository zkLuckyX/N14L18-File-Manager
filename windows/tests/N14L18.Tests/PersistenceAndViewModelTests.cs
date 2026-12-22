using N14L18.Core;
using N14L18.Core.Models;
using N14L18.Core.ViewModels;
using N14L18.Services;
using Xunit;

namespace N14L18.Tests;

public sealed class PersistenceAndViewModelTests
{
    [Fact]
    public void SettingsService_RoundTripsAndRecoversFromCorruptedJson()
    {
        using var tmp = new TempDirFixture();
        string settingsPath = Path.Combine(tmp.Root, "settings.json");
        var svc = new SettingsService(settingsPath);

        var s = svc.Load();
        s.ThemeMode = AppThemeMode.Light;
        s.AccentName = "Emerald";
        s.WindowWidth = 1440;
        svc.Save(s);

        var reloaded = new SettingsService(settingsPath).Load();
        Assert.Equal(AppThemeMode.Light, reloaded.ThemeMode);
        Assert.Equal("Emerald", reloaded.AccentName);
        Assert.Equal(1440, reloaded.WindowWidth);

        // Corrupt JSON fallback
        File.WriteAllText(settingsPath, "{not valid json!!!");
        var recovered = new SettingsService(settingsPath).Load();
        Assert.Equal(AppThemeMode.System, recovered.ThemeMode);
        Assert.True(File.Exists(settingsPath + ".bak"));
    }

    [Fact]
    public void BookmarkService_PinRenameReorderRemoveAndDetectBroken()
    {
        using var tmp = new TempDirFixture();
        string dirA = tmp.CreateSubDir("FolderA");
        string dirB = tmp.CreateSubDir("FolderB");
        var svc = new BookmarkService(Path.Combine(tmp.Root, "bookmarks.json"));

        var bA = svc.Add(dirA, "Work");
        var bB = svc.Add(dirB, "Media");
        svc.Rename(bA.Id, "Projects");
        svc.Reorder([bB.Id, bA.Id]);

        var loaded = svc.Load();
        Assert.Equal(2, loaded.Count);
        Assert.Equal("Media", loaded[0].Label);
        Assert.Equal("Projects", loaded[1].Label);

        Directory.Delete(dirA);
        svc.RefreshAvailability();
        loaded = svc.Load();
        Assert.False(loaded.First(x => x.Id == bA.Id).IsAvailable);

        svc.Remove(bA.Id);
        Assert.Single(svc.Load());
    }

    [Fact]
    public void RecentLocationsAndLogger_WorkOfflineSafely()
    {
        using var tmp = new TempDirFixture();
        var recent = new RecentLocationsService(Path.Combine(tmp.Root, "recent.json"));
        recent.Record(tmp.CreateSubDir("r1"));
        recent.Record(tmp.CreateSubDir("r2"));
        recent.Record(AppConstants.HomeUri); // virtual ignored
        Assert.Equal(2, recent.Load().Count);
        recent.Clear();
        Assert.Empty(recent.Load());

        var log = new LoggingService(Path.Combine(tmp.Root, "Logs"));
        log.Info("Hello\nInjectedLine");
        string logContent = File.ReadAllText(Directory.GetFiles(log.LogsDirectory, "*.log")[0]);
        Assert.Contains("Hello InjectedLine", logContent);
        log.ClearLogs();
        Assert.Empty(Directory.GetFiles(log.LogsDirectory, "*.log"));
    }

    [Fact]
    public async Task UndoService_UndoesAndRedoesRenameAndRecycleBin()
    {
        using var tmp = new TempDirFixture();
        string orig = tmp.CreateFile("a.txt", "data");
        string renamed = Path.Combine(tmp.Root, "b.txt");
        File.Move(orig, renamed);

        var platform = new FakePlatformService(tmp.Root);
        var undo = new UndoService();
        undo.Record(new UndoRecord
        {
            Kind = UndoActionKind.Rename,
            Description = "Rename a to b",
            PathPairs = [(orig, renamed)]
        });

        Assert.True(undo.CanUndo);
        var (ok1, _) = await undo.UndoAsync(platform);
        Assert.True(ok1);
        Assert.True(File.Exists(orig));
        Assert.True(undo.CanRedo);

        var (ok2, _) = await undo.RedoAsync(platform);
        Assert.True(ok2);
        Assert.True(File.Exists(renamed));
    }

    [Fact]
    public async Task MainViewModel_TabsIndependentHistory_Reopen_DualPane_AndBrokenPath()
    {
        using var tmp = new TempDirFixture();
        string d1 = tmp.CreateSubDir("one");
        string d2 = tmp.CreateSubDir("two");
        string d3 = tmp.CreateSubDir("three");
        tmp.CreateFile("one/file.txt", "x");
        tmp.CreateSubDir("one", "aaa_folder");

        var log = new LoggingService(Path.Combine(tmp.Root, "Logs"));
        var settings = new SettingsService(Path.Combine(tmp.Root, "settings.json"), log);
        var s = settings.Load();
        s.RestoreLastTabs = false;
        settings.Save(s);

        var vm = new MainViewModel(
            new FileSystemService(log),
            new FileOperationService(log),
            new SearchService(log),
            settings,
            new BookmarkService(Path.Combine(tmp.Root, "bm.json"), log),
            new RecentLocationsService(Path.Combine(tmp.Root, "rec.json"), log),
            new SavedSearchService(Path.Combine(tmp.Root, "ss.json"), log),
            new ArchiveService(log),
            new UndoService(log),
            new PreviewService(),
            null,
            new FakePlatformService(tmp.Root),
            new FakeClipboardService(),
            new FakeDialogService(),
            new SyncDispatcherService(),
            log);

        await vm.InitializeAsync(d1);
        Assert.Single(vm.Tabs);
        var tab1 = vm.SelectedTab!;

        // Folder-first sorting check
        Assert.Equal("aaa_folder", tab1.Items[0].Name);
        Assert.Equal("file.txt", tab1.Items[1].Name);

        await tab1.NavigateAsync(d2);
        await tab1.NavigateAsync(d3);
        Assert.True(tab1.CanGoBack);
        await tab1.GoBackAsync();
        Assert.Equal(d2, tab1.CurrentPath);

        // Open second tab independently
        var tab2 = await vm.OpenNewTabAsync(d1);
        Assert.Equal(2, vm.Tabs.Count);
        Assert.Equal(d1, tab2.CurrentPath);
        Assert.Equal(d2, tab1.CurrentPath);

        // Close and reopen tab
        vm.CloseTab(tab2);
        Assert.Single(vm.Tabs);
        Assert.True(vm.ReopenClosedTabCommand.CanExecute(null));
        vm.ReopenClosedTabCommand.Execute(null);
        Assert.Equal(2, vm.Tabs.Count);

        // Dual-pane toggle
        vm.IsDualPaneOpen = true;
        Assert.NotNull(vm.SecondaryPane);

        // Missing folder error state (no crash)
        await tab1.NavigateAsync(Path.Combine(tmp.Root, "does_not_exist"));
        Assert.True(tab1.HasError);

        vm.Dispose();
    }
}
