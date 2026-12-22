namespace N14L18.Core.Models;

/// <summary>
/// Persisted user configuration stored under %LOCALAPPDATA%\N14L18\settings.json.
/// </summary>
public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 1;

    // Appearance
    public AppThemeMode ThemeMode { get; set; } = AppThemeMode.System;
    public string AccentName { get; set; } = "Steel Blue";

    // Navigation & tabs
    public StartLocationMode StartLocationMode { get; set; } = StartLocationMode.Home;
    public string CustomStartFolder { get; set; } = string.Empty;
    public bool RestoreLastTabs { get; set; } = true;
    public List<string> LastOpenTabs { get; set; } = new();
    public int LastActiveTabIndex { get; set; }
    public bool TrackRecentLocations { get; set; } = true;

    // File display
    public ViewMode DefaultViewMode { get; set; } = ViewMode.Details;
    public SortColumn DefaultSortColumn { get; set; } = SortColumn.Name;
    public SortDirection DefaultSortDirection { get; set; } = SortDirection.Ascending;
    public bool FoldersFirst { get; set; } = true;
    public bool ShowFileExtensions { get; set; } = true;
    public bool ShowHiddenFiles { get; set; }
    public bool ShowSystemFiles { get; set; }

    // File operations
    public bool ConfirmBeforePermanentDelete { get; set; } = true;
    public bool ConfirmBeforeRecycleDelete { get; set; }
    public bool FollowSymlinksInRecursiveOps { get; set; }

    // Search
    public bool SearchIncludeHiddenByDefault { get; set; }
    public long MaxContentSearchSizeBytes { get; set; } = AppConstants.DefaultMaxContentSearchBytes;

    // Thumbnails & cache
    public bool EnableThumbnails { get; set; } = true;

    // Window & layout geometry
    public double WindowWidth { get; set; } = 1280;
    public double WindowHeight { get; set; } = 800;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public bool WindowMaximized { get; set; }
    public double SidebarWidth { get; set; } = 240;
    public bool IsSidebarCollapsed { get; set; }
    public bool IsPreviewPaneOpen { get; set; }
    public double PreviewPaneWidth { get; set; } = 300;
    public bool IsDualPaneOpen { get; set; }

    // Privacy & logs
    public bool EnableFileLogging { get; set; } = true;

    /// <summary>
    /// Validates loaded values and repairs any out-of-range or invalid settings safely.
    /// </summary>
    public void Sanitize()
    {
        if (!Enum.IsDefined(ThemeMode)) ThemeMode = AppThemeMode.System;
        if (!Enum.IsDefined(StartLocationMode)) StartLocationMode = StartLocationMode.Home;
        if (!Enum.IsDefined(DefaultViewMode)) DefaultViewMode = ViewMode.Details;
        if (!Enum.IsDefined(DefaultSortColumn)) DefaultSortColumn = SortColumn.Name;
        if (!Enum.IsDefined(DefaultSortDirection)) DefaultSortDirection = SortDirection.Ascending;

        if (!AppConstants.AccentPresets.Any(p => string.Equals(p.Name, AccentName, StringComparison.OrdinalIgnoreCase)))
            AccentName = AppConstants.AccentPresets[0].Name;

        CustomStartFolder ??= string.Empty;
        LastOpenTabs ??= new List<string>();
        LastOpenTabs = LastOpenTabs.Where(p => !string.IsNullOrWhiteSpace(p)).Take(32).ToList();
        if (LastActiveTabIndex < 0 || LastActiveTabIndex >= Math.Max(1, LastOpenTabs.Count))
            LastActiveTabIndex = 0;

        if (double.IsNaN(WindowWidth) || WindowWidth < 640 || WindowWidth > 10000) WindowWidth = 1280;
        if (double.IsNaN(WindowHeight) || WindowHeight < 480 || WindowHeight > 10000) WindowHeight = 800;
        if (double.IsNaN(SidebarWidth) || SidebarWidth < 160 || SidebarWidth > 600) SidebarWidth = 240;
        if (double.IsNaN(PreviewPaneWidth) || PreviewPaneWidth < 200 || PreviewPaneWidth > 800) PreviewPaneWidth = 300;
        if (MaxContentSearchSizeBytes < 1024 || MaxContentSearchSizeBytes > 100 * 1024 * 1024)
            MaxContentSearchSizeBytes = AppConstants.DefaultMaxContentSearchBytes;

        if (WindowLeft.HasValue && (double.IsNaN(WindowLeft.Value) || Math.Abs(WindowLeft.Value) > 20000))
            WindowLeft = null;
        if (WindowTop.HasValue && (double.IsNaN(WindowTop.Value) || Math.Abs(WindowTop.Value) > 20000))
            WindowTop = null;
    }

    public AppSettings Clone()
    {
        return new AppSettings
        {
            SchemaVersion = SchemaVersion,
            ThemeMode = ThemeMode,
            AccentName = AccentName,
            StartLocationMode = StartLocationMode,
            CustomStartFolder = CustomStartFolder,
            RestoreLastTabs = RestoreLastTabs,
            LastOpenTabs = new List<string>(LastOpenTabs),
            LastActiveTabIndex = LastActiveTabIndex,
            TrackRecentLocations = TrackRecentLocations,
            DefaultViewMode = DefaultViewMode,
            DefaultSortColumn = DefaultSortColumn,
            DefaultSortDirection = DefaultSortDirection,
            FoldersFirst = FoldersFirst,
            ShowFileExtensions = ShowFileExtensions,
            ShowHiddenFiles = ShowHiddenFiles,
            ShowSystemFiles = ShowSystemFiles,
            ConfirmBeforePermanentDelete = ConfirmBeforePermanentDelete,
            ConfirmBeforeRecycleDelete = ConfirmBeforeRecycleDelete,
            FollowSymlinksInRecursiveOps = FollowSymlinksInRecursiveOps,
            SearchIncludeHiddenByDefault = SearchIncludeHiddenByDefault,
            MaxContentSearchSizeBytes = MaxContentSearchSizeBytes,
            EnableThumbnails = EnableThumbnails,
            WindowWidth = WindowWidth,
            WindowHeight = WindowHeight,
            WindowLeft = WindowLeft,
            WindowTop = WindowTop,
            WindowMaximized = WindowMaximized,
            SidebarWidth = SidebarWidth,
            IsSidebarCollapsed = IsSidebarCollapsed,
            IsPreviewPaneOpen = IsPreviewPaneOpen,
            PreviewPaneWidth = PreviewPaneWidth,
            IsDualPaneOpen = IsDualPaneOpen,
            EnableFileLogging = EnableFileLogging
        };
    }
}
