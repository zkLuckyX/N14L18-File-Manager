using N14L18.Core.Models;

namespace N14L18.Core.Interfaces;

public interface ILoggingService
{
    void Info(string message);
    void Warning(string message);
    void Error(string message, Exception? ex = null);
    string LogsDirectory { get; }
    void ClearLogs();
}

public interface ISettingsService
{
    AppSettings Current { get; }
    event EventHandler<AppSettings>? SettingsChanged;
    AppSettings Load();
    void Save(AppSettings settings);
    AppSettings ResetToDefaults();
}

public interface IBookmarkService
{
    IReadOnlyList<BookmarkItem> Load();
    void Save(IReadOnlyList<BookmarkItem> bookmarks);
    BookmarkItem Add(string path, string? label = null);
    void Remove(string id);
    void Rename(string id, string newLabel);
    void Reorder(IReadOnlyList<string> orderedIds);
    void RefreshAvailability();
}

public interface IRecentLocationsService
{
    IReadOnlyList<string> Load();
    void Record(string path);
    void Clear();
}

public interface ISavedSearchService
{
    IReadOnlyList<SavedSearch> Load();
    void Save(IReadOnlyList<SavedSearch> searches);
    SavedSearch Add(SavedSearch search);
    void Remove(string id);
}

public interface IFileSystemService
{
    Task<IReadOnlyList<FileItem>> ListDirectoryAsync(
        string path,
        bool includeHidden,
        bool includeSystem,
        bool showExtensions,
        CancellationToken cancellationToken = default);

    IReadOnlyList<DriveEntry> GetDrives();
    ItemPropertiesInfo GetItemProperties(string path, IPlatformService? platform = null);
    void SetAttributes(string path, bool isReadOnly, bool isHidden);
    string? ResolveParentPath(string path);
    bool Exists(string path);
    bool IsDirectory(string path);
}

public interface IFileOperationService
{
    Task<FileOperationResult> CopyAsync(
        IReadOnlyList<string> sources,
        string destinationDirectory,
        Func<FileConflictRequest, Task<FileConflictResponse>> conflictResolver,
        FileOperationProgress progress,
        bool followSymlinks = false,
        CancellationToken cancellationToken = default);

    Task<FileOperationResult> MoveAsync(
        IReadOnlyList<string> sources,
        string destinationDirectory,
        Func<FileConflictRequest, Task<FileConflictResponse>> conflictResolver,
        FileOperationProgress progress,
        bool followSymlinks = false,
        CancellationToken cancellationToken = default);

    Task<FileOperationResult> RenameAsync(string sourcePath, string newName, CancellationToken cancellationToken = default);

    Task<FileOperationResult> CreateFolderAsync(string parentDirectory, string name, CancellationToken cancellationToken = default);

    Task<FileOperationResult> CreateTextFileAsync(string parentDirectory, string name, CancellationToken cancellationToken = default);

    Task<FileOperationResult> PermanentDeleteAsync(
        IReadOnlyList<string> paths,
        FileOperationProgress progress,
        CancellationToken cancellationToken = default);

    Task<FileOperationResult> DeleteToRecycleBinAsync(
        IReadOnlyList<string> paths,
        IPlatformService platform,
        FileOperationProgress progress,
        CancellationToken cancellationToken = default);
}

public interface IUndoService
{
    event EventHandler? Changed;
    bool CanUndo { get; }
    bool CanRedo { get; }
    string? NextUndoDescription { get; }
    string? NextRedoDescription { get; }
    void Record(UndoRecord record);
    Task<(bool Success, string Message)> UndoAsync(IPlatformService platform, CancellationToken cancellationToken = default);
    Task<(bool Success, string Message)> RedoAsync(IPlatformService platform, CancellationToken cancellationToken = default);
    void Clear();
}

public interface ISearchService
{
    Task SearchAsync(
        SearchOptions options,
        Action<SearchResultItem> onMatch,
        IProgress<SearchProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

public interface IArchiveService
{
    Task<IReadOnlyList<ArchiveEntrySummary>> ListZipEntriesAsync(string zipPath, CancellationToken cancellationToken = default);

    Task<FileOperationResult> CreateZipAsync(
        IReadOnlyList<string> sourcePaths,
        string destinationZipPath,
        FileOperationProgress progress,
        CancellationToken cancellationToken = default);

    Task<FileOperationResult> ExtractZipAsync(
        string zipPath,
        string destinationDirectory,
        Func<FileConflictRequest, Task<FileConflictResponse>> conflictResolver,
        FileOperationProgress progress,
        CancellationToken cancellationToken = default);
}

public interface IDuplicateFinderService
{
    Task<IReadOnlyList<DuplicateGroup>> FindDuplicatesAsync(
        string rootPath,
        bool includeHidden,
        bool followSymlinks,
        IProgress<DuplicateScanProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

public interface IFolderSizeService
{
    Task<FolderSizeStats> CalculateFolderStatsAsync(
        string path,
        bool followSymlinks = false,
        IProgress<FolderSizeStats>? progress = null,
        CancellationToken cancellationToken = default);

    Task<FolderSizeAnalysisResult> AnalyzeAsync(
        string rootPath,
        bool followSymlinks = false,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);
}

public interface IBatchRenameService
{
    IReadOnlyList<BatchRenamePreviewItem> BuildPreview(
        IReadOnlyList<FileItem> items,
        BatchRenameOptions options);

    Task<FileOperationResult> ApplyAsync(
        IReadOnlyList<BatchRenamePreviewItem> previewItems,
        CancellationToken cancellationToken = default);
}

public interface IPreviewService
{
    Task<PreviewContent> LoadPreviewAsync(string path, CancellationToken cancellationToken = default);
}
