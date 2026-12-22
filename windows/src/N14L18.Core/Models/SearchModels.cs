using N14L18.Core.Formatting;

namespace N14L18.Core.Models;

public sealed class SearchOptions
{
    public required string RootPath { get; init; }
    public string Query { get; init; } = string.Empty;
    public string ExtensionFilter { get; init; } = string.Empty;
    public SearchItemFilter ItemFilter { get; init; } = SearchItemFilter.All;
    public long? MinSizeBytes { get; init; }
    public long? MaxSizeBytes { get; init; }
    public DateTime? ModifiedAfter { get; init; }
    public DateTime? ModifiedBefore { get; init; }
    public bool IncludeHidden { get; init; }
    public bool IncludeSystem { get; init; }
    public bool SearchSubfolders { get; init; } = true;
    public bool SearchFileContents { get; init; }
    public long MaxContentFileSizeBytes { get; init; } = AppConstants.DefaultMaxContentSearchBytes;
    public bool FollowSymlinks { get; init; }
    public int MaxResults { get; init; } = 50000;
}

public sealed class SearchResultItem
{
    public required FileItem Item { get; init; }
    public required string FolderPath { get; init; }
    public string? MatchSnippet { get; init; }

    public string Name => Item.Name;
    public string FullPath => Item.FullPath;
    public string Extension => Item.Extension;
    public string DisplaySize => Item.DisplaySize;
    public string DisplayDateModified => Item.DisplayDateModified;
    public bool IsDirectory => Item.IsDirectory;
}

public sealed class SearchProgress
{
    public int ItemsScanned { get; init; }
    public int DirectoriesScanned { get; init; }
    public int MatchesFound { get; init; }
    public int SkippedFolders { get; init; }
    public string CurrentPath { get; init; } = string.Empty;
    public bool IsComplete { get; init; }
    public bool WasCancelled { get; init; }
    public bool HitResultLimit { get; init; }
}

public sealed class SavedSearch
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public required string Name { get; set; }
    public required string RootPath { get; set; }
    public string Query { get; set; } = string.Empty;
    public string ExtensionFilter { get; set; } = string.Empty;
    public SearchItemFilter ItemFilter { get; set; } = SearchItemFilter.All;
    public bool IncludeHidden { get; set; }
    public bool SearchFileContents { get; set; }
    public long? MinSizeBytes { get; set; }
    public long? MaxSizeBytes { get; set; }
    public DateTime? ModifiedAfter { get; set; }
    public DateTime? ModifiedBefore { get; set; }
    public string Summary => $"{Name} — \"{Query}\" in {RootPath}" +
        (MinSizeBytes.HasValue ? $" (≥{ByteSizeFormatter.Format(MinSizeBytes.Value)})" : string.Empty);
}
