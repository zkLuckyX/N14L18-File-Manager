using N14L18.Core.Interfaces;
using N14L18.Core.Models;

namespace N14L18.Tests;

public sealed class TempDirFixture : IDisposable
{
    public string Root { get; }

    public TempDirFixture()
    {
        Root = Path.Combine(Path.GetTempPath(), "N14L18_Tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public string CreateSubDir(params string[] segments)
    {
        string path = Path.Combine([Root, .. segments]);
        Directory.CreateDirectory(path);
        return path;
    }

    public string CreateFile(string relativePath, string content = "sample")
    {
        string full = Path.Combine(Root, relativePath);
        string? dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(full, content);
        return full;
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Root))
                Directory.Delete(Root, recursive: true);
        }
        catch { }
    }
}

public sealed class SyncDispatcherService : IDispatcherService
{
    public void Invoke(Action action) => action();
    public Task InvokeAsync(Action action) { action(); return Task.CompletedTask; }
}

public sealed class FakePlatformService : IPlatformService
{
    private readonly string _baseDir;
    public List<string> RecycledPaths { get; } = new();
    public List<string> RestoredPaths { get; } = new();
    public List<string> OpenedPaths { get; } = new();

    public event EventHandler? DrivesChanged;
    public event EventHandler? SystemThemeChanged;

    public FakePlatformService(string baseDir)
    {
        _baseDir = baseDir;
    }

    public string GetKnownFolderPath(KnownFolderKind kind)
    {
        string p = Path.Combine(_baseDir, "Known_" + kind);
        Directory.CreateDirectory(p);
        return p;
    }

    public bool IsSystemDarkTheme() => true;
    public void OpenWithDefaultApp(string path) => OpenedPaths.Add(path);
    public void ShowInExplorer(string path) { }
    public void OpenTerminal(string directoryPath, bool powerShell) { }
    public string GetFileTypeDescription(string path, bool isDirectory) => isDirectory ? "File folder" : "File";
    public string GetAssociatedAppName(string path) => "TestApp";

    public (bool Success, string Error) MoveToRecycleBin(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
            return (false, "Not found");
        RecycledPaths.Add(path);
        string bin = Path.Combine(_baseDir, ".fake_recycle");
        Directory.CreateDirectory(bin);
        string dst = Path.Combine(bin, Path.GetFileName(path) + "_" + Guid.NewGuid().ToString("N")[..6]);
        if (Directory.Exists(path)) Directory.Move(path, dst);
        else File.Move(path, dst);
        return (true, string.Empty);
    }

    public (bool Success, string Error) RestoreFromRecycleBin(string originalPath)
    {
        RestoredPaths.Add(originalPath);
        File.WriteAllText(originalPath, "restored");
        return (true, string.Empty);
    }

    public void OpenRecycleBin() { }
    public bool IsPathAccessible(string path) => File.Exists(path) || Directory.Exists(path);
    public void StartWatchers() { }
    public void StopWatchers() { }
    public void RaiseDrivesChanged() => DrivesChanged?.Invoke(this, EventArgs.Empty);
    public void RaiseThemeChanged() => SystemThemeChanged?.Invoke(this, EventArgs.Empty);
}

public sealed class FakeClipboardService : IClipboardService
{
    private List<string> _paths = new();
    private bool _isCut;
    public string LastText { get; private set; } = string.Empty;

    public void SetFileDropList(IReadOnlyList<string> paths, bool isCut)
    {
        _paths = paths.ToList();
        _isCut = isCut;
    }

    public (IReadOnlyList<string> Paths, bool IsCut) GetFileDropList() => (_paths.ToList(), _isCut);
    public bool HasFileDropList() => _paths.Count > 0;
    public void SetText(string text) => LastText = text;
}

public sealed class FakeDialogService : IDialogService
{
    public Func<FileConflictRequest, FileConflictResponse>? ConflictHandler { get; set; }
    public bool ConfirmDeleteResult { get; set; } = true;
    public string? PromptResult { get; set; }
    public List<string> Errors { get; } = new();

    public Task<FileConflictResponse> ShowConflictDialogAsync(FileConflictRequest request) =>
        Task.FromResult(ConflictHandler?.Invoke(request) ?? new FileConflictResponse(ConflictResolution.Skip, false));
    public bool ConfirmRecycleDelete(IReadOnlyList<string> paths) => ConfirmDeleteResult;
    public bool ConfirmPermanentDelete(IReadOnlyList<string> paths) => ConfirmDeleteResult;
    public string? PromptText(string title, string message, string initialValue = "") => PromptResult;
    public string? PickFolder(string title, string? initialPath = null) => null;
    public string? PickSaveZipFile(string suggestedName, string? initialDirectory = null) => null;
    public void ShowInfo(string title, string message) { }
    public void ShowError(string title, string message, string? technicalDetails = null, string? affectedFolder = null) => Errors.Add($"{title}: {message}");
    public void ShowProperties(string path) { }
    public void ShowSettings() { }
    public void ShowAbout() { }
    public void ShowHelp() { }
    public void ShowBatchRename(IReadOnlyList<FileItem> items, Action onApplied) { }
    public void ShowDuplicateFinder(string initialPath, Action onChanged) { }
    public void ShowFolderSizeAnalyzer(string initialPath, Action<string> onNavigate) { }
}
