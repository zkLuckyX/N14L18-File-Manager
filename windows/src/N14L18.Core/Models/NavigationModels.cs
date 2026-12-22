using N14L18.Core.Formatting;

namespace N14L18.Core.Models;

public sealed class DriveEntry
{
    public required string Name { get; init; }
    public required string RootPath { get; init; }
    public string VolumeLabel { get; init; } = string.Empty;
    public string FileSystem { get; init; } = string.Empty;
    public DriveCategory Category { get; init; } = DriveCategory.Unknown;
    public bool IsReady { get; init; }
    public long TotalBytes { get; init; }
    public long FreeBytes { get; init; }
    public long UsedBytes => Math.Max(0, TotalBytes - FreeBytes);

    public double UsedFraction => TotalBytes > 0 ? Math.Clamp((double)UsedBytes / TotalBytes, 0.0, 1.0) : 0.0;

    public string DisplayTitle
    {
        get
        {
            string trimmed = Name.TrimEnd('\\', '/');
            if (string.IsNullOrWhiteSpace(VolumeLabel))
                return string.IsNullOrEmpty(trimmed) ? RootPath : trimmed;
            return $"{VolumeLabel} ({trimmed})";
        }
    }

    public string CapacitySummary => IsReady && TotalBytes > 0
        ? $"{ByteSizeFormatter.Format(FreeBytes)} free of {ByteSizeFormatter.Format(TotalBytes)}"
        : "Not ready";
}

public sealed class BreadcrumbItem
{
    public required string Label { get; init; }
    public required string TargetPath { get; init; }
    public bool IsLast { get; init; }
}

public sealed class BookmarkItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public required string Label { get; set; }
    public required string Path { get; set; }
    public int Order { get; set; }
    public bool IsAvailable { get; set; } = true;
}

public sealed class SidebarLocation
{
    public required string Label { get; init; }
    public required string Path { get; init; }
    public required string IconKey { get; init; }
    public bool IsAvailable { get; init; } = true;
    public bool IsUserBookmark { get; init; }
    public string? BookmarkId { get; init; }
    public string? Subtitle { get; init; }
    public double UsedFraction { get; init; }
    public bool ShowCapacityBar { get; init; }
}
