namespace N14L18.Core;

/// <summary>
/// Centralised product branding and local storage constants for N14L18.
/// </summary>
public static class AppConstants
{
    public const string AppName = "N14L18";
    public const string AppDescription = "File Manager";
    public const string AppVersion = "1.0.0";
    public const string WindowTitle = "N14L18";

    /// <summary>
    /// Virtual navigation targets used in the sidebar and address bar.
    /// </summary>
    public const string HomeUri = "n14l18://home";
    public const string ThisPcUri = "n14l18://thispc";
    public const string RecycleBinUri = "shell:RecycleBinFolder";

    /// <summary>
    /// Maximum file size previewed as plain text without truncation warnings (2 MB).
    /// </summary>
    public const long MaxTextPreviewBytes = 2 * 1024 * 1024;

    /// <summary>
    /// Maximum file size scanned for plain-text content search by default (10 MB).
    /// </summary>
    public const long DefaultMaxContentSearchBytes = 10 * 1024 * 1024;

    /// <summary>
    /// Copy buffer size (1 MB) to avoid loading large files into RAM.
    /// </summary>
    public const int CopyBufferSize = 1024 * 1024;

    /// <summary>
    /// Maximum number of reversible undo records retained in memory.
    /// </summary>
    public const int MaxUndoHistory = 50;

    /// <summary>
    /// Maximum recent locations remembered locally.
    /// </summary>
    public const int MaxRecentLocations = 20;

    /// <summary>
    /// Maximum combined log file storage cap in bytes (10 MB).
    /// </summary>
    public const long MaxTotalLogBytes = 10 * 1024 * 1024;

    /// <summary>
    /// Maximum size of a single log file before rotation (2 MB).
    /// </summary>
    public const long MaxSingleLogFileBytes = 2 * 1024 * 1024;

    public static readonly IReadOnlyList<AccentPreset> AccentPresets = new[]
    {
        new AccentPreset("Steel Blue", "#3B82F6", "#2563EB", "#60A5FA"),
        new AccentPreset("Teal",       "#14B8A6", "#0D9488", "#2DD4BF"),
        new AccentPreset("Emerald",    "#10B981", "#059669", "#34D399"),
        new AccentPreset("Amber",      "#D97706", "#B45309", "#F59E0B"),
        new AccentPreset("Slate Rose", "#E11D48", "#BE123C", "#FB7185"),
        new AccentPreset("Graphite",   "#64748B", "#475569", "#94A3B8"),
    };

    public static string GetAppDataDirectory()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            localAppData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        }
        return Path.Combine(localAppData, AppName);
    }

    public static string GetSettingsPath() => Path.Combine(GetAppDataDirectory(), "settings.json");
    public static string GetBookmarksPath() => Path.Combine(GetAppDataDirectory(), "bookmarks.json");
    public static string GetRecentLocationsPath() => Path.Combine(GetAppDataDirectory(), "recent.json");
    public static string GetSavedSearchesPath() => Path.Combine(GetAppDataDirectory(), "saved_searches.json");
    public static string GetLogsDirectory() => Path.Combine(GetAppDataDirectory(), "Logs");
    public static string GetThumbnailCacheDirectory() => Path.Combine(GetAppDataDirectory(), "ThumbCache");

    public static readonly HashSet<string> DefaultTextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".log", ".csv", ".tsv", ".json", ".xml", ".yaml", ".yml",
        ".ini", ".cfg", ".conf", ".toml", ".cs", ".xaml", ".csproj", ".sln",
        ".props", ".targets", ".js", ".ts", ".jsx", ".tsx", ".css", ".html",
        ".htm", ".sql", ".py", ".sh", ".ps1", ".bat", ".cmd", ".c", ".cpp",
        ".h", ".hpp", ".java", ".go", ".rs", ".rb", ".php", ".svg", ".gitignore",
        ".editorconfig", ".env"
    };

    public static readonly HashSet<string> SupportedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".ico", ".tif", ".tiff"
    };

    public static readonly HashSet<string> MediaMetadataExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".wma",
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm"
    };

    public static bool IsVirtualPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        return path.StartsWith("n14l18://", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, RecycleBinUri, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed record AccentPreset(string Name, string PrimaryHex, string DarkHex, string LightHex);
