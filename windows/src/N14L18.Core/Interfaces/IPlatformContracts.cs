using N14L18.Core.Models;

namespace N14L18.Core.Interfaces;

public interface IPlatformService
{
    event EventHandler? DrivesChanged;
    event EventHandler? SystemThemeChanged;

    string GetKnownFolderPath(KnownFolderKind kind);
    bool IsSystemDarkTheme();
    void OpenWithDefaultApp(string path);
    void ShowInExplorer(string path);
    void OpenTerminal(string directoryPath, bool powerShell);
    string GetFileTypeDescription(string path, bool isDirectory);
    string GetAssociatedAppName(string path);
    (bool Success, string Error) MoveToRecycleBin(string path);
    (bool Success, string Error) RestoreFromRecycleBin(string originalPath);
    void OpenRecycleBin();
    bool IsPathAccessible(string path);
    void StartWatchers();
    void StopWatchers();
}

public interface IClipboardService
{
    void SetFileDropList(IReadOnlyList<string> paths, bool isCut);
    (IReadOnlyList<string> Paths, bool IsCut) GetFileDropList();
    bool HasFileDropList();
    void SetText(string text);
}

public interface IThumbnailService
{
    Task<byte[]?> GetThumbnailAsync(string path, int size, CancellationToken cancellationToken = default);
    void ClearCache();
    long GetCacheSizeBytes();
}

public interface IDispatcherService
{
    void Invoke(Action action);
    Task InvokeAsync(Action action);
}

public interface IDialogService
{
    Task<FileConflictResponse> ShowConflictDialogAsync(FileConflictRequest request);
    bool ConfirmRecycleDelete(IReadOnlyList<string> paths);
    bool ConfirmPermanentDelete(IReadOnlyList<string> paths);
    string? PromptText(string title, string message, string initialValue = "");
    string? PickFolder(string title, string? initialPath = null);
    string? PickSaveZipFile(string suggestedName, string? initialDirectory = null);
    void ShowInfo(string title, string message);
    void ShowError(string title, string message, string? technicalDetails = null, string? affectedFolder = null);
    void ShowProperties(string path);
    void ShowSettings();
    void ShowAbout();
    void ShowHelp();
    void ShowBatchRename(IReadOnlyList<FileItem> items, Action onApplied);
    void ShowDuplicateFinder(string initialPath, Action onChanged);
    void ShowFolderSizeAnalyzer(string initialPath, Action<string> onNavigate);
}
