using N14L18.Core.Formatting;

namespace N14L18.Core.Models;

public sealed class FolderSizeStats
{
    public long TotalBytes { get; init; }
    public int FileCount { get; init; }
    public int FolderCount { get; init; }
    public int SkippedFolders { get; init; }
    public bool WasCancelled { get; init; }
}

public sealed class FolderSizeNode
{
    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public bool IsDirectory { get; init; }
    public long SizeBytes { get; set; }
    public int FileCount { get; set; }
    public int FolderCount { get; set; }
    public double PercentOfParent { get; set; }
    public bool IsInaccessible { get; init; }
    public string DisplaySize => ByteSizeFormatter.Format(SizeBytes);
    public string DisplayPercent => $"{PercentOfParent:F1}%";
    public List<FolderSizeNode> Children { get; } = new();
}

public sealed class FolderSizeAnalysisResult
{
    public required FolderSizeNode Root { get; init; }
    public int SkippedFolders { get; init; }
    public bool WasCancelled { get; init; }
    public TimeSpan Elapsed { get; init; }
}

public sealed class BatchRenameOptions
{
    public string Prefix { get; init; } = string.Empty;
    public string Suffix { get; init; } = string.Empty;
    public string FindText { get; init; } = string.Empty;
    public string ReplaceText { get; init; } = string.Empty;
    public bool CaseSensitiveReplace { get; init; }
    public bool ApplyToExtension { get; init; }
    public bool UseNumbering { get; init; }
    public string NumberingPattern { get; init; } = "{name}_{num}";
    public int StartNumber { get; init; } = 1;
    public int NumberStep { get; init; } = 1;
    public int NumberPadding { get; init; } = 2;
}

public sealed class BatchRenamePreviewItem
{
    public required string OriginalPath { get; init; }
    public required string OriginalName { get; init; }
    public required string ProposedName { get; init; }
    public required string ProposedPath { get; init; }
    public required bool IsDirectory { get; init; }
    public bool HasChange => !string.Equals(OriginalName, ProposedName, StringComparison.Ordinal);
    public bool HasError { get; init; }
    public string ErrorMessage { get; init; } = string.Empty;
}

public sealed class DuplicateFileEntry
{
    public required string FullPath { get; init; }
    public required string Name { get; init; }
    public required string FolderPath { get; init; }
    public long SizeBytes { get; init; }
    public DateTime? DateModified { get; init; }
    public bool IsSelectedForRemoval { get; set; }
    public string DisplaySize => ByteSizeFormatter.Format(SizeBytes);
    public string DisplayDateModified => DateModified?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? string.Empty;
}

public sealed class DuplicateGroup
{
    public required string HashHex { get; init; }
    public long SizeBytes { get; init; }
    public List<DuplicateFileEntry> Files { get; } = new();
    public long WastedBytes => SizeBytes * Math.Max(0, Files.Count - 1);
    public string DisplayHeader => $"{Files.Count} identical files • {ByteSizeFormatter.Format(SizeBytes)} each • {ByteSizeFormatter.Format(WastedBytes)} recoverable";
}

public sealed class DuplicateScanProgress
{
    public int FilesEnumerated { get; init; }
    public int CandidateGroups { get; init; }
    public int FilesHashed { get; init; }
    public int TotalFilesToHash { get; init; }
    public int SkippedItems { get; init; }
    public string CurrentFile { get; init; } = string.Empty;
    public bool IsComplete { get; init; }
    public bool WasCancelled { get; init; }
}

public sealed class ArchiveEntrySummary
{
    public required string FullName { get; init; }
    public long UncompressedSize { get; init; }
    public long CompressedSize { get; init; }
    public bool IsDirectory { get; init; }
}

public sealed class PreviewContent
{
    public PreviewKind Kind { get; init; } = PreviewKind.None;
    public string FilePath { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string TextContent { get; init; } = string.Empty;
    public bool IsTruncated { get; init; }
    public string MetadataSummary { get; init; } = string.Empty;
    public string NoticeMessage { get; init; } = string.Empty;
    public byte[]? ImageBytes { get; init; }
}

public sealed class UndoRecord
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public UndoActionKind Kind { get; init; }
    public required string Description { get; init; }
    public List<(string OriginalPath, string CurrentPath)> PathPairs { get; init; } = new();
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
}

public sealed class ItemPropertiesInfo
{
    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public required string TypeDescription { get; init; }
    public string Extension { get; init; } = string.Empty;
    public bool IsDirectory { get; init; }
    public long ExactBytes { get; init; }
    public DateTime? Created { get; init; }
    public DateTime? Modified { get; init; }
    public DateTime? Accessed { get; init; }
    public bool IsReadOnly { get; init; }
    public bool IsHidden { get; init; }
    public bool IsSystem { get; init; }
    public bool IsReparsePoint { get; init; }
    public string OpensWith { get; init; } = string.Empty;
    public DriveEntry? Drive { get; init; }
}
