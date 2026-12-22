using System.Collections.ObjectModel;
using System.Windows.Input;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;
using N14L18.Core.Mvvm;
using N14L18.Core.Validation;

namespace N14L18.Core.ViewModels;

/// <summary>
/// Root coordinator ViewModel for N14L18 managing tabs, optional dual-pane view,
/// sidebar/bookmarks/drives, file operations queue, undo/redo, and application settings.
/// </summary>
public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly IFileSystemService _fileSystem;
    private readonly IFileOperationService _fileOps;
    private readonly ISearchService _searchService;
    private readonly ISettingsService _settingsService;
    private readonly IBookmarkService _bookmarks;
    private readonly IRecentLocationsService _recentLocations;
    private readonly ISavedSearchService _savedSearches;
    private readonly IArchiveService _archiveService;
    private readonly IUndoService _undoService;
    private readonly IPreviewService _previewService;
    private readonly IThumbnailService? _thumbnailService;
    private readonly IPlatformService _platform;
    private readonly IClipboardService _clipboard;
    private readonly IDialogService _dialogs;
    private readonly IDispatcherService _dispatcher;
    private readonly ILoggingService _log;

    private readonly Stack<string> _closedTabs = new();

    private AppSettings _settings;
    private PaneViewModel? _selectedTab;
    private PaneViewModel? _secondaryPane;
    private bool _isSecondaryPaneFocused;
    private bool _isSidebarCollapsed;
    private bool _isPreviewPaneOpen;
    private bool _isDualPaneOpen;
    private string _statusMessage = "Ready";
    private bool _isOperationsPanelVisible;

    public MainViewModel(
        IFileSystemService fileSystem,
        IFileOperationService fileOps,
        ISearchService searchService,
        ISettingsService settingsService,
        IBookmarkService bookmarks,
        IRecentLocationsService recentLocations,
        ISavedSearchService savedSearches,
        IArchiveService archiveService,
        IUndoService undoService,
        IPreviewService previewService,
        IThumbnailService? thumbnailService,
        IPlatformService platform,
        IClipboardService clipboard,
        IDialogService dialogs,
        IDispatcherService dispatcher,
        ILoggingService log)
    {
        _fileSystem = fileSystem;
        _fileOps = fileOps;
        _searchService = searchService;
        _settingsService = settingsService;
        _bookmarks = bookmarks;
        _recentLocations = recentLocations;
        _savedSearches = savedSearches;
        _archiveService = archiveService;
        _undoService = undoService;
        _previewService = previewService;
        _thumbnailService = thumbnailService;
        _platform = platform;
        _clipboard = clipboard;
        _dialogs = dialogs;
        _dispatcher = dispatcher;
        _log = log;

        _settings = _settingsService.Load();
        _isSidebarCollapsed = _settings.IsSidebarCollapsed;
        _isPreviewPaneOpen = _settings.IsPreviewPaneOpen;
        _isDualPaneOpen = _settings.IsDualPaneOpen;

        _settingsService.SettingsChanged += OnSettingsChanged;
        _undoService.Changed += OnUndoChanged;
        _platform.DrivesChanged += (_, _) => _dispatcher.Invoke(RefreshSidebar);

        BuildCommands();
    }

    public ObservableCollection<PaneViewModel> Tabs { get; } = new();
    public ObservableCollection<SidebarLocation> QuickAccessItems { get; } = new();
    public ObservableCollection<SidebarLocation> BookmarkItems { get; } = new();
    public ObservableCollection<SidebarLocation> DriveItems { get; } = new();
    public ObservableCollection<FileOperationProgress> ActiveOperations { get; } = new();
    public ObservableCollection<SavedSearch> SavedSearches { get; } = new();

    public AppSettings Settings => _settings;

    public PaneViewModel? SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (SetProperty(ref _selectedTab, value))
            {
                _isSecondaryPaneFocused = false;
                OnPropertyChanged(nameof(ActivePane));
                OnPropertyChanged(nameof(WindowTitleText));
            }
        }
    }

    public PaneViewModel? SecondaryPane
    {
        get => _secondaryPane;
        private set => SetProperty(ref _secondaryPane, value);
    }

    public PaneViewModel? ActivePane => (_isDualPaneOpen && _isSecondaryPaneFocused && _secondaryPane != null)
        ? _secondaryPane
        : _selectedTab;

    public string WindowTitleText
    {
        get
        {
            string? title = ActivePane?.TabTitle;
            return string.IsNullOrWhiteSpace(title)
                ? AppConstants.WindowTitle
                : $"{title} — {AppConstants.AppName}";
        }
    }

    public bool IsSidebarCollapsed
    {
        get => _isSidebarCollapsed;
        set
        {
            if (SetProperty(ref _isSidebarCollapsed, value))
            {
                _settings.IsSidebarCollapsed = value;
                _settingsService.Save(_settings);
            }
        }
    }

    public bool IsPreviewPaneOpen
    {
        get => _isPreviewPaneOpen;
        set
        {
            if (SetProperty(ref _isPreviewPaneOpen, value))
            {
                _settings.IsPreviewPaneOpen = value;
                _settingsService.Save(_settings);
                if (value && ActivePane?.ActiveItem != null)
                    _ = ActivePane.LoadPreviewAsync(ActivePane.ActiveItem.FullPath);
            }
        }
    }

    public bool IsDualPaneOpen
    {
        get => _isDualPaneOpen;
        set
        {
            if (SetProperty(ref _isDualPaneOpen, value))
            {
                _settings.IsDualPaneOpen = value;
                _settingsService.Save(_settings);
                if (value && SecondaryPane == null)
                {
                    SecondaryPane = CreatePane();
                    string startPath = _selectedTab?.CurrentPath ?? GetInitialStartPath();
                    _ = SecondaryPane.NavigateAsync(startPath, recordHistory: false);
                }
                else if (!value)
                {
                    _isSecondaryPaneFocused = false;
                }
                OnPropertyChanged(nameof(ActivePane));
            }
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public bool IsOperationsPanelVisible
    {
        get => _isOperationsPanelVisible;
        set => SetProperty(ref _isOperationsPanelVisible, value);
    }

    public bool CanUndo => _undoService.CanUndo;
    public bool CanRedo => _undoService.CanRedo;
    public string UndoTooltip => _undoService.CanUndo ? $"Undo: {_undoService.NextUndoDescription} (Ctrl+Z)" : "Nothing to undo";
    public string RedoTooltip => _undoService.CanRedo ? $"Redo: {_undoService.NextRedoDescription} (Ctrl+Y)" : "Nothing to redo";
    public bool HasActiveOperations => ActiveOperations.Any(o => o.IsActive);

    // Commands
    public ICommand NewTabCommand { get; private set; } = null!;
    public ICommand CloseTabCommand { get; private set; } = null!;
    public ICommand ReopenClosedTabCommand { get; private set; } = null!;
    public ICommand NextTabCommand { get; private set; } = null!;
    public ICommand PreviousTabCommand { get; private set; } = null!;
    public ICommand BackCommand { get; private set; } = null!;
    public ICommand ForwardCommand { get; private set; } = null!;
    public ICommand UpCommand { get; private set; } = null!;
    public ICommand RefreshCommand { get; private set; } = null!;
    public ICommand ToggleSidebarCommand { get; private set; } = null!;
    public ICommand TogglePreviewCommand { get; private set; } = null!;
    public ICommand ToggleDualPaneCommand { get; private set; } = null!;
    public ICommand CreateFolderCommand { get; private set; } = null!;
    public ICommand CreateTextFileCommand { get; private set; } = null!;
    public ICommand CopyCommand { get; private set; } = null!;
    public ICommand CutCommand { get; private set; } = null!;
    public ICommand PasteCommand { get; private set; } = null!;
    public ICommand DeleteCommand { get; private set; } = null!;
    public ICommand PermanentDeleteCommand { get; private set; } = null!;
    public ICommand UndoCommand { get; private set; } = null!;
    public ICommand RedoCommand { get; private set; } = null!;
    public ICommand CopyFullPathCommand { get; private set; } = null!;
    public ICommand CopyFileNameCommand { get; private set; } = null!;
    public ICommand PropertiesCommand { get; private set; } = null!;
    public ICommand OpenSettingsCommand { get; private set; } = null!;
    public ICommand OpenAboutCommand { get; private set; } = null!;
    public ICommand OpenHelpCommand { get; private set; } = null!;
    public ICommand OpenBatchRenameCommand { get; private set; } = null!;
    public ICommand OpenDuplicateFinderCommand { get; private set; } = null!;
    public ICommand OpenFolderSizeCommand { get; private set; } = null!;
    public ICommand CreateZipCommand { get; private set; } = null!;
    public ICommand ExtractZipHereCommand { get; private set; } = null!;
    public ICommand ExtractZipToFolderCommand { get; private set; } = null!;
    public ICommand PinCurrentFolderCommand { get; private set; } = null!;
    public ICommand ClearRecentLocationsCommand { get; private set; } = null!;
    public ICommand OpenCmdHereCommand { get; private set; } = null!;
    public ICommand OpenPowerShellHereCommand { get; private set; } = null!;
    public ICommand ShowInExplorerCommand { get; private set; } = null!;
    public ICommand CopyToOtherPaneCommand { get; private set; } = null!;
    public ICommand MoveToOtherPaneCommand { get; private set; } = null!;

    private void BuildCommands()
    {
        NewTabCommand = new RelayCommand(() => _ = OpenNewTabAsync(GetInitialStartPath()));
        CloseTabCommand = new RelayCommand(tab =>
        {
            var target = tab as PaneViewModel ?? SelectedTab;
            if (target != null) CloseTab(target);
        });
        ReopenClosedTabCommand = new RelayCommand(() =>
        {
            if (_closedTabs.Count > 0) _ = OpenNewTabAsync(_closedTabs.Pop());
        }, () => _closedTabs.Count > 0);
        NextTabCommand = new RelayCommand(() => CycleTab(1));
        PreviousTabCommand = new RelayCommand(() => CycleTab(-1));

        BackCommand = new AsyncRelayCommand(() => ActivePane != null ? ActivePane.GoBackAsync() : Task.CompletedTask);
        ForwardCommand = new AsyncRelayCommand(() => ActivePane != null ? ActivePane.GoForwardAsync() : Task.CompletedTask);
        UpCommand = new AsyncRelayCommand(() => ActivePane != null ? ActivePane.GoUpAsync() : Task.CompletedTask);
        RefreshCommand = new AsyncRelayCommand(async () =>
        {
            RefreshSidebar();
            if (ActivePane != null) await ActivePane.RefreshAsync();
        });

        ToggleSidebarCommand = new RelayCommand(() => IsSidebarCollapsed = !IsSidebarCollapsed);
        TogglePreviewCommand = new RelayCommand(() => IsPreviewPaneOpen = !IsPreviewPaneOpen);
        ToggleDualPaneCommand = new RelayCommand(() => IsDualPaneOpen = !IsDualPaneOpen);

        CreateFolderCommand = new AsyncRelayCommand(CreateNewFolderAsync);
        CreateTextFileCommand = new AsyncRelayCommand(CreateNewTextFileAsync);
        CopyCommand = new RelayCommand(CopySelectionToClipboard);
        CutCommand = new RelayCommand(CutSelectionToClipboard);
        PasteCommand = new AsyncRelayCommand(() => PasteFromClipboardAsync());
        DeleteCommand = new AsyncRelayCommand(() => DeleteSelectionAsync(permanent: false));
        PermanentDeleteCommand = new AsyncRelayCommand(() => DeleteSelectionAsync(permanent: true));
        UndoCommand = new AsyncRelayCommand(UndoAsync);
        RedoCommand = new AsyncRelayCommand(RedoAsync);
        CopyFullPathCommand = new RelayCommand(CopySelectedFullPaths);
        CopyFileNameCommand = new RelayCommand(CopySelectedFileNames);
        PropertiesCommand = new RelayCommand(ShowPropertiesForSelectionOrCurrent);

        OpenSettingsCommand = new RelayCommand(() => _dialogs.ShowSettings());
        OpenAboutCommand = new RelayCommand(() => _dialogs.ShowAbout());
        OpenHelpCommand = new RelayCommand(() => _dialogs.ShowHelp());
        OpenBatchRenameCommand = new RelayCommand(OpenBatchRenameForSelection);
        OpenDuplicateFinderCommand = new RelayCommand(OpenDuplicateFinderForCurrent);
        OpenFolderSizeCommand = new RelayCommand(OpenFolderSizeForCurrent);
        CreateZipCommand = new AsyncRelayCommand(CreateZipFromSelectionAsync);
        ExtractZipHereCommand = new AsyncRelayCommand(() => ExtractSelectedZipAsync(chooseFolder: false));
        ExtractZipToFolderCommand = new AsyncRelayCommand(() => ExtractSelectedZipAsync(chooseFolder: true));

        PinCurrentFolderCommand = new RelayCommand(() =>
        {
            if (ActivePane != null && !AppConstants.IsVirtualPath(ActivePane.CurrentPath))
                PinBookmark(ActivePane.CurrentPath);
        });
        ClearRecentLocationsCommand = new RelayCommand(() =>
        {
            _recentLocations.Clear();
            foreach (var tab in Tabs) tab.UpdateRecentFolders(Array.Empty<string>());
            SecondaryPane?.UpdateRecentFolders(Array.Empty<string>());
            StatusMessage = "Cleared recent locations.";
        });
        OpenCmdHereCommand = new RelayCommand(() => OpenTerminalHere(powerShell: false));
        OpenPowerShellHereCommand = new RelayCommand(() => OpenTerminalHere(powerShell: true));
        ShowInExplorerCommand = new RelayCommand(ShowSelectedInExplorer);
        CopyToOtherPaneCommand = new AsyncRelayCommand(() => TransferToOtherPaneAsync(isMove: false));
        MoveToOtherPaneCommand = new AsyncRelayCommand(() => TransferToOtherPaneAsync(isMove: true));
    }

    public async Task InitializeAsync(string? initialPathArg = null)
    {
        RefreshSidebar();
        LoadSavedSearches();

        if (!string.IsNullOrWhiteSpace(initialPathArg) && Directory.Exists(initialPathArg))
        {
            await OpenNewTabAsync(initialPathArg);
        }
        else if (_settings.RestoreLastTabs && _settings.LastOpenTabs.Count > 0)
        {
            int activeIdx = Math.Clamp(_settings.LastActiveTabIndex, 0, _settings.LastOpenTabs.Count - 1);
            for (int i = 0; i < _settings.LastOpenTabs.Count; i++)
            {
                await OpenNewTabAsync(_settings.LastOpenTabs[i], switchToTab: i == activeIdx);
            }
        }
        else
        {
            await OpenNewTabAsync(GetInitialStartPath());
        }

        if (_isDualPaneOpen)
        {
            SecondaryPane = CreatePane();
            await SecondaryPane.NavigateAsync(_selectedTab?.CurrentPath ?? GetInitialStartPath(), recordHistory: false);
        }
    }

    public void SetPaneFocus(bool secondary)
    {
        if (!_isDualPaneOpen) secondary = false;
        _isSecondaryPaneFocused = secondary;
        OnPropertyChanged(nameof(ActivePane));
        OnPropertyChanged(nameof(WindowTitleText));
    }

    public async Task<PaneViewModel> OpenNewTabAsync(string path, bool switchToTab = true)
    {
        var pane = CreatePane();
        Tabs.Add(pane);
        if (switchToTab || SelectedTab == null)
            SelectedTab = pane;
        await pane.NavigateAsync(path, recordHistory: false);
        OnPropertyChanged(nameof(WindowTitleText));
        return pane;
    }

    public void CloseTab(PaneViewModel tab)
    {
        if (Tabs.Count <= 1)
        {
            // Keep at least one tab open; reset to Home
            _ = tab.NavigateAsync(AppConstants.HomeUri);
            return;
        }

        int idx = Tabs.IndexOf(tab);
        if (idx < 0) return;

        _closedTabs.Push(tab.CurrentPath);
        Tabs.RemoveAt(idx);
        tab.Dispose();

        if (SelectedTab == tab)
        {
            int nextIdx = Math.Clamp(idx, 0, Tabs.Count - 1);
            SelectedTab = Tabs[nextIdx];
        }
        (ReopenClosedTabCommand as RelayCommand)?.RaiseCanExecuteChanged();
        SaveSessionTabs();
    }

    public void SaveSessionTabs()
    {
        _settings.LastOpenTabs = Tabs.Select(t => t.CurrentPath).ToList();
        _settings.LastActiveTabIndex = _selectedTab != null ? Math.Max(0, Tabs.IndexOf(_selectedTab)) : 0;
        _settingsService.Save(_settings);
    }

    public void RefreshSidebar()
    {
        var quick = new List<SidebarLocation>
        {
            new() { Label = "Home", Path = AppConstants.HomeUri, IconKey = "IconHome", IsAvailable = true },
            new() { Label = "Desktop", Path = _platform.GetKnownFolderPath(KnownFolderKind.Desktop), IconKey = "IconDesktop" },
            new() { Label = "Downloads", Path = _platform.GetKnownFolderPath(KnownFolderKind.Downloads), IconKey = "IconDownloads" },
            new() { Label = "Documents", Path = _platform.GetKnownFolderPath(KnownFolderKind.Documents), IconKey = "IconDocuments" },
            new() { Label = "Pictures", Path = _platform.GetKnownFolderPath(KnownFolderKind.Pictures), IconKey = "IconPictures" },
            new() { Label = "Music", Path = _platform.GetKnownFolderPath(KnownFolderKind.Music), IconKey = "IconMusic" },
            new() { Label = "Videos", Path = _platform.GetKnownFolderPath(KnownFolderKind.Videos), IconKey = "IconVideos" },
            new() { Label = "This PC", Path = AppConstants.ThisPcUri, IconKey = "IconThisPc", IsAvailable = true },
            new() { Label = "Recycle Bin", Path = AppConstants.RecycleBinUri, IconKey = "IconTrash", IsAvailable = true }
        };

        var loadedBookmarks = _bookmarks.Load();
        var drives = _fileSystem.GetDrives();

        _dispatcher.Invoke(() =>
        {
            QuickAccessItems.Clear();
            foreach (var q in quick)
            {
                bool avail = AppConstants.IsVirtualPath(q.Path) || (!string.IsNullOrEmpty(q.Path) && Directory.Exists(q.Path));
                QuickAccessItems.Add(new SidebarLocation
                {
                    Label = q.Label,
                    Path = q.Path,
                    IconKey = q.IconKey,
                    IsAvailable = avail
                });
            }

            BookmarkItems.Clear();
            foreach (var b in loadedBookmarks)
            {
                BookmarkItems.Add(new SidebarLocation
                {
                    Label = b.Label,
                    Path = b.Path,
                    IconKey = b.IsAvailable ? "IconPin" : "IconWarning",
                    IsAvailable = b.IsAvailable,
                    IsUserBookmark = true,
                    BookmarkId = b.Id
                });
            }

            DriveItems.Clear();
            foreach (var d in drives)
            {
                DriveItems.Add(new SidebarLocation
                {
                    Label = d.DisplayTitle,
                    Path = d.RootPath,
                    IconKey = d.Category == DriveCategory.Removable ? "IconUsb"
                        : d.Category == DriveCategory.Network ? "IconNetwork"
                        : "IconDrive",
                    IsAvailable = d.IsReady,
                    Subtitle = d.CapacitySummary,
                    UsedFraction = d.UsedFraction,
                    ShowCapacityBar = d.IsReady && d.TotalBytes > 0
                });
            }
        });
    }

    public void PinBookmark(string path, string? label = null)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        _bookmarks.Add(path, label);
        RefreshSidebar();
        StatusMessage = $"Pinned '{label ?? Path.GetFileName(path)}' to bookmarks.";
    }

    public void RemoveBookmark(string id)
    {
        _bookmarks.Remove(id);
        RefreshSidebar();
        StatusMessage = "Removed bookmark.";
    }

    public void RenameBookmark(string id, string newLabel)
    {
        _bookmarks.Rename(id, newLabel);
        RefreshSidebar();
    }

    public void ReorderBookmarks(IReadOnlyList<string> orderedIds)
    {
        _bookmarks.Reorder(orderedIds);
        RefreshSidebar();
    }

    public void LoadSavedSearches()
    {
        var items = _savedSearches.Load();
        _dispatcher.Invoke(() =>
        {
            SavedSearches.Clear();
            foreach (var s in items) SavedSearches.Add(s);
        });
    }

    public void SaveCurrentSearch()
    {
        if (ActivePane == null || AppConstants.IsVirtualPath(ActivePane.CurrentPath)) return;
        string? name = _dialogs.PromptText("Save Search", "Enter a name for this saved search:",
            string.IsNullOrWhiteSpace(ActivePane.SearchQuery) ? Path.GetFileName(ActivePane.CurrentPath) : ActivePane.SearchQuery);
        if (string.IsNullOrWhiteSpace(name)) return;
        _savedSearches.Add(ActivePane.CreateSavedSearch(name.Trim()));
        LoadSavedSearches();
        StatusMessage = $"Saved search '{name.Trim()}'.";
    }

    public void RemoveSavedSearch(string id)
    {
        _savedSearches.Remove(id);
        LoadSavedSearches();
    }

    public async Task CreateNewFolderAsync()
    {
        var pane = ActivePane;
        if (pane == null || AppConstants.IsVirtualPath(pane.CurrentPath)) return;
        string? name = _dialogs.PromptText("New Folder", "Enter folder name:", "New Folder");
        if (string.IsNullOrWhiteSpace(name)) return;

        var res = await _fileOps.CreateFolderAsync(pane.CurrentPath, name.Trim());
        if (res.Status == FileOperationStatus.Completed)
        {
            StatusMessage = res.SummaryMessage;
            await pane.RefreshAsync(res.CreatedOrTargetPaths);
        }
        else
        {
            _dialogs.ShowError("Could Not Create Folder", res.SummaryMessage, res.Errors.FirstOrDefault()?.TechnicalDetails, pane.CurrentPath);
        }
    }

    public async Task CreateNewTextFileAsync()
    {
        var pane = ActivePane;
        if (pane == null || AppConstants.IsVirtualPath(pane.CurrentPath)) return;
        string? name = _dialogs.PromptText("New Text File", "Enter file name:", "New Text Document.txt");
        if (string.IsNullOrWhiteSpace(name)) return;

        var res = await _fileOps.CreateTextFileAsync(pane.CurrentPath, name.Trim());
        if (res.Status == FileOperationStatus.Completed)
        {
            StatusMessage = res.SummaryMessage;
            await pane.RefreshAsync(res.CreatedOrTargetPaths);
        }
        else
        {
            _dialogs.ShowError("Could Not Create File", res.SummaryMessage, res.Errors.FirstOrDefault()?.TechnicalDetails, pane.CurrentPath);
        }
    }

    public async Task RenameItemAsync(FileItem item, string newName)
    {
        var pane = ActivePane;
        if (pane == null) return;

        var res = await _fileOps.RenameAsync(item.FullPath, newName);
        if (res.Status == FileOperationStatus.Completed)
        {
            if (res.MovedPairs.Count > 0)
            {
                _undoService.Record(new UndoRecord
                {
                    Kind = UndoActionKind.Rename,
                    Description = $"Rename '{item.Name}' to '{newName}'",
                    PathPairs = res.MovedPairs.Select(p => (p.Source, p.Destination)).ToList()
                });
            }
            StatusMessage = res.SummaryMessage;
            await pane.RefreshAsync(res.CreatedOrTargetPaths);
        }
        else
        {
            _dialogs.ShowError("Rename Failed", res.SummaryMessage, res.Errors.FirstOrDefault()?.TechnicalDetails, pane.CurrentPath);
        }
    }

    public void CopySelectionToClipboard()
    {
        var paths = ActivePane?.GetSelectedPaths() ?? Array.Empty<string>();
        if (paths.Count == 0) return;
        _clipboard.SetFileDropList(paths, isCut: false);
        StatusMessage = $"Copied {paths.Count} item(s) to clipboard.";
    }

    public void CutSelectionToClipboard()
    {
        var paths = ActivePane?.GetSelectedPaths() ?? Array.Empty<string>();
        if (paths.Count == 0) return;
        _clipboard.SetFileDropList(paths, isCut: true);
        StatusMessage = $"Cut {paths.Count} item(s) — paste into a destination folder to move.";
    }

    public async Task PasteFromClipboardAsync(string? destinationOverride = null)
    {
        var pane = ActivePane;
        string? dest = destinationOverride ?? pane?.CurrentPath;
        if (string.IsNullOrWhiteSpace(dest) || AppConstants.IsVirtualPath(dest)) return;
        if (!_clipboard.HasFileDropList())
        {
            StatusMessage = "Clipboard does not contain files or folders.";
            return;
        }

        var (paths, isCut) = _clipboard.GetFileDropList();
        if (paths.Count == 0) return;

        await ExecuteTransferOperationAsync(paths, dest, isCut);
    }

    public async Task ExecuteTransferOperationAsync(IReadOnlyList<string> sources, string destinationDirectory, bool isMove)
    {
        var cts = new CancellationTokenSource();
        var progress = new FileOperationProgress
        {
            Kind = isMove ? FileOperationKind.Move : FileOperationKind.Copy,
            Title = isMove ? $"Moving {sources.Count} item(s)" : $"Copying {sources.Count} item(s)",
            SourceSummary = sources.Count == 1 ? sources[0] : $"{sources.Count} selected items",
            DestinationPath = destinationDirectory
        };
        progress.AttachCancellation(cts);

        _dispatcher.Invoke(() =>
        {
            ActiveOperations.Insert(0, progress);
            IsOperationsPanelVisible = true;
            OnPropertyChanged(nameof(HasActiveOperations));
        });

        try
        {
            var result = isMove
                ? await _fileOps.MoveAsync(sources, destinationDirectory, _dialogs.ShowConflictDialogAsync, progress, _settings.FollowSymlinksInRecursiveOps, cts.Token)
                : await _fileOps.CopyAsync(sources, destinationDirectory, _dialogs.ShowConflictDialogAsync, progress, _settings.FollowSymlinksInRecursiveOps, cts.Token);

            if (isMove && result.MovedPairs.Count > 0)
            {
                _undoService.Record(new UndoRecord
                {
                    Kind = UndoActionKind.Move,
                    Description = $"Move {result.MovedPairs.Count} item(s) to {Path.GetFileName(destinationDirectory)}",
                    PathPairs = result.MovedPairs.ToList()
                });
            }

            StatusMessage = result.SummaryMessage;
            if (result.Errors.Count > 0)
            {
                string detail = string.Join(Environment.NewLine, result.Errors.Select(e => $"{e.Path}: {e.Message}"));
                _dialogs.ShowError(
                    $"{(isMove ? "Move" : "Copy")} Completed with Errors",
                    result.SummaryMessage + Environment.NewLine + detail.Split(Environment.NewLine).FirstOrDefault(),
                    detail,
                    destinationDirectory);
            }

            await RefreshVisiblePanesAsync(result.CreatedOrTargetPaths);
        }
        finally
        {
            cts.Dispose();
            OnPropertyChanged(nameof(HasActiveOperations));
        }
    }

    public async Task DeleteSelectionAsync(bool permanent)
    {
        var pane = ActivePane;
        if (pane == null) return;
        var paths = pane.GetSelectedPaths();
        if (paths.Count == 0) return;

        if (permanent)
        {
            if (_settings.ConfirmBeforePermanentDelete && !_dialogs.ConfirmPermanentDelete(paths))
                return;
        }
        else
        {
            if (_settings.ConfirmBeforeRecycleDelete && !_dialogs.ConfirmRecycleDelete(paths))
                return;
        }

        var cts = new CancellationTokenSource();
        var progress = new FileOperationProgress
        {
            Kind = permanent ? FileOperationKind.PermanentDelete : FileOperationKind.DeleteToRecycleBin,
            Title = permanent ? $"Permanently deleting {paths.Count} item(s)" : $"Moving {paths.Count} item(s) to Recycle Bin",
            SourceSummary = paths.Count == 1 ? paths[0] : $"{paths.Count} items"
        };
        progress.AttachCancellation(cts);

        _dispatcher.Invoke(() =>
        {
            ActiveOperations.Insert(0, progress);
            IsOperationsPanelVisible = true;
            OnPropertyChanged(nameof(HasActiveOperations));
        });

        try
        {
            var res = permanent
                ? await _fileOps.PermanentDeleteAsync(paths, progress, cts.Token)
                : await _fileOps.DeleteToRecycleBinAsync(paths, _platform, progress, cts.Token);

            if (!permanent && res.CreatedOrTargetPaths.Count > 0)
            {
                _undoService.Record(new UndoRecord
                {
                    Kind = UndoActionKind.DeleteToRecycleBin,
                    Description = $"Delete {res.CreatedOrTargetPaths.Count} item(s) to Recycle Bin",
                    PathPairs = res.CreatedOrTargetPaths.Select(p => (p, p)).ToList()
                });
            }

            StatusMessage = res.SummaryMessage;
            if (res.Errors.Count > 0)
            {
                string detail = string.Join(Environment.NewLine, res.Errors.Select(e => $"{e.Path}: {e.Message}"));
                _dialogs.ShowError("Delete Completed with Errors", res.SummaryMessage, detail, pane.CurrentPath);
            }
            await RefreshVisiblePanesAsync();
        }
        finally
        {
            cts.Dispose();
            OnPropertyChanged(nameof(HasActiveOperations));
        }
    }

    public async Task UndoAsync()
    {
        var (ok, msg) = await _undoService.UndoAsync(_platform);
        StatusMessage = msg;
        if (!ok && msg != "Nothing to undo.") _dialogs.ShowInfo("Undo", msg);
        await RefreshVisiblePanesAsync();
    }

    public async Task RedoAsync()
    {
        var (ok, msg) = await _undoService.RedoAsync(_platform);
        StatusMessage = msg;
        if (!ok && msg != "Nothing to redo.") _dialogs.ShowInfo("Redo", msg);
        await RefreshVisiblePanesAsync();
    }

    public async Task CreateZipFromSelectionAsync()
    {
        var pane = ActivePane;
        if (pane == null) return;
        var paths = pane.GetSelectedPaths();
        if (paths.Count == 0) return;

        string suggested = paths.Count == 1
            ? Path.GetFileNameWithoutExtension(paths[0]) + ".zip"
            : Path.GetFileName(pane.CurrentPath.TrimEnd('\\', '/')) + ".zip";
        if (string.IsNullOrWhiteSpace(suggested) || suggested == ".zip") suggested = "Archive.zip";

        string? destZip = _dialogs.PickSaveZipFile(suggested, pane.CurrentPath);
        if (string.IsNullOrWhiteSpace(destZip)) return;

        var cts = new CancellationTokenSource();
        var progress = new FileOperationProgress
        {
            Kind = FileOperationKind.CreateZip,
            Title = $"Creating {Path.GetFileName(destZip)}",
            DestinationPath = destZip
        };
        progress.AttachCancellation(cts);
        _dispatcher.Invoke(() => { ActiveOperations.Insert(0, progress); IsOperationsPanelVisible = true; OnPropertyChanged(nameof(HasActiveOperations)); });

        try
        {
            var res = await _archiveService.CreateZipAsync(paths, destZip, progress, cts.Token);
            StatusMessage = res.SummaryMessage;
            if (res.Errors.Count > 0)
                _dialogs.ShowError("ZIP Archive Errors", res.SummaryMessage, string.Join(Environment.NewLine, res.Errors.Select(e => $"{e.Path}: {e.Message}")), pane.CurrentPath);
            await pane.RefreshAsync(res.CreatedOrTargetPaths);
        }
        finally
        {
            cts.Dispose();
            OnPropertyChanged(nameof(HasActiveOperations));
        }
    }

    public async Task ExtractSelectedZipAsync(bool chooseFolder)
    {
        var pane = ActivePane;
        if (pane == null) return;
        var zip = pane.GetSelectedItems().FirstOrDefault(i => i.IsArchiveZip);
        if (zip == null) return;

        string destDir;
        if (chooseFolder)
        {
            string? picked = _dialogs.PickFolder("Extract ZIP To Folder", pane.CurrentPath);
            if (string.IsNullOrWhiteSpace(picked)) return;
            destDir = picked;
        }
        else
        {
            destDir = Path.Combine(Path.GetDirectoryName(zip.FullPath) ?? pane.CurrentPath, Path.GetFileNameWithoutExtension(zip.Name));
        }

        var cts = new CancellationTokenSource();
        var progress = new FileOperationProgress
        {
            Kind = FileOperationKind.ExtractZip,
            Title = $"Extracting {zip.Name}",
            DestinationPath = destDir
        };
        progress.AttachCancellation(cts);
        _dispatcher.Invoke(() => { ActiveOperations.Insert(0, progress); IsOperationsPanelVisible = true; OnPropertyChanged(nameof(HasActiveOperations)); });

        try
        {
            var res = await _archiveService.ExtractZipAsync(zip.FullPath, destDir, _dialogs.ShowConflictDialogAsync, progress, cts.Token);
            StatusMessage = res.SummaryMessage;
            if (res.Errors.Count > 0)
                _dialogs.ShowError("ZIP Extraction Errors", res.SummaryMessage, string.Join(Environment.NewLine, res.Errors.Select(e => $"{e.Path}: {e.Message}")), destDir);
            await pane.RefreshAsync();
        }
        finally
        {
            cts.Dispose();
            OnPropertyChanged(nameof(HasActiveOperations));
        }
    }

    private async Task TransferToOtherPaneAsync(bool isMove)
    {
        if (!_isDualPaneOpen || _selectedTab == null || _secondaryPane == null) return;
        var srcPane = ActivePane!;
        var dstPane = ReferenceEquals(srcPane, _selectedTab) ? _secondaryPane : _selectedTab;
        if (AppConstants.IsVirtualPath(dstPane.CurrentPath)) return;
        var paths = srcPane.GetSelectedPaths();
        if (paths.Count == 0) return;
        await ExecuteTransferOperationAsync(paths, dstPane.CurrentPath, isMove);
    }

    private void OpenBatchRenameForSelection()
    {
        var items = ActivePane?.GetSelectedItems();
        if (items == null || items.Count < 1) return;
        _dialogs.ShowBatchRename(items, () => _ = RefreshVisiblePanesAsync());
    }

    private void OpenDuplicateFinderForCurrent()
    {
        string path = ActivePane != null && !AppConstants.IsVirtualPath(ActivePane.CurrentPath)
            ? ActivePane.CurrentPath
            : _platform.GetKnownFolderPath(KnownFolderKind.Documents);
        _dialogs.ShowDuplicateFinder(path, () => _ = RefreshVisiblePanesAsync());
    }

    private void OpenFolderSizeForCurrent()
    {
        string path = ActivePane != null && !AppConstants.IsVirtualPath(ActivePane.CurrentPath)
            ? ActivePane.CurrentPath
            : _platform.GetKnownFolderPath(KnownFolderKind.Documents);
        _dialogs.ShowFolderSizeAnalyzer(path, target =>
        {
            if (ActivePane != null && Directory.Exists(target))
                _ = ActivePane.NavigateAsync(target);
        });
    }

    private void CopySelectedFullPaths()
    {
        var paths = ActivePane?.GetSelectedPaths();
        if (paths == null || paths.Count == 0)
        {
            if (ActivePane != null && !AppConstants.IsVirtualPath(ActivePane.CurrentPath))
                _clipboard.SetText(ActivePane.CurrentPath);
            return;
        }
        _clipboard.SetText(string.Join(Environment.NewLine, paths));
        StatusMessage = $"Copied {paths.Count} path(s).";
    }

    private void CopySelectedFileNames()
    {
        var items = ActivePane?.GetSelectedItems();
        if (items == null || items.Count == 0) return;
        _clipboard.SetText(string.Join(Environment.NewLine, items.Select(i => i.Name)));
        StatusMessage = $"Copied {items.Count} filename(s).";
    }

    private void ShowPropertiesForSelectionOrCurrent()
    {
        var pane = ActivePane;
        if (pane == null) return;
        string? target = pane.GetSelectedPaths().FirstOrDefault() ?? (AppConstants.IsVirtualPath(pane.CurrentPath) ? null : pane.CurrentPath);
        if (target != null) _dialogs.ShowProperties(target);
    }

    public void ShowPropertiesForPath(string path)
    {
        if (!string.IsNullOrWhiteSpace(path))
            _dialogs.ShowProperties(path);
    }

    private void OpenTerminalHere(bool powerShell)
    {
        var pane = ActivePane;
        if (pane == null || AppConstants.IsVirtualPath(pane.CurrentPath)) return;
        _platform.OpenTerminal(pane.CurrentPath, powerShell);
    }

    private void ShowSelectedInExplorer()
    {
        var pane = ActivePane;
        if (pane == null) return;
        string? target = pane.GetSelectedPaths().FirstOrDefault() ?? (AppConstants.IsVirtualPath(pane.CurrentPath) ? null : pane.CurrentPath);
        if (target != null) _platform.ShowInExplorer(target);
    }

    public void OpenItem(FileItem item, bool newTab = false)
    {
        if (item.IsDirectory)
        {
            if (newTab) _ = OpenNewTabAsync(item.FullPath);
            else if (ActivePane != null) _ = ActivePane.NavigateAsync(item.FullPath);
        }
        else
        {
            try
            {
                _platform.OpenWithDefaultApp(item.FullPath);
            }
            catch (Exception ex)
            {
                _dialogs.ShowError("Could Not Open File", $"Windows could not open '{item.Name}'.", ex.Message, item.ParentPath);
            }
        }
    }

    public void ClearCompletedOperations()
    {
        var toRemove = ActiveOperations.Where(o => !o.IsActive).ToList();
        foreach (var op in toRemove) ActiveOperations.Remove(op);
        if (ActiveOperations.Count == 0) IsOperationsPanelVisible = false;
        OnPropertyChanged(nameof(HasActiveOperations));
    }

    public async Task RefreshVisiblePanesAsync(IReadOnlyList<string>? selectPaths = null)
    {
        if (_selectedTab != null && !AppConstants.IsVirtualPath(_selectedTab.CurrentPath))
            await _selectedTab.RefreshAsync(selectPaths);
        if (_isDualPaneOpen && _secondaryPane != null && !AppConstants.IsVirtualPath(_secondaryPane.CurrentPath))
            await _secondaryPane.RefreshAsync();
    }

    private PaneViewModel CreatePane()
    {
        var pane = new PaneViewModel(_fileSystem, _searchService, _previewService, _thumbnailService, _platform, _dispatcher, () => _settings, _log);
        pane.PathNavigated += (_, path) =>
        {
            if (_settings.TrackRecentLocations && !AppConstants.IsVirtualPath(path))
            {
                _recentLocations.Record(path);
                pane.UpdateRecentFolders(_recentLocations.Load());
            }
            OnPropertyChanged(nameof(WindowTitleText));
        };
        pane.UpdateRecentFolders(_recentLocations.Load());
        return pane;
    }

    private void CycleTab(int delta)
    {
        if (Tabs.Count <= 1 || SelectedTab == null) return;
        int idx = Tabs.IndexOf(SelectedTab);
        int next = (idx + delta + Tabs.Count) % Tabs.Count;
        SelectedTab = Tabs[next];
    }

    private string GetInitialStartPath() => _settings.StartLocationMode switch
    {
        StartLocationMode.ThisPc => AppConstants.ThisPcUri,
        StartLocationMode.CustomFolder when !string.IsNullOrWhiteSpace(_settings.CustomStartFolder) => _settings.CustomStartFolder,
        _ => AppConstants.HomeUri
    };

    private void OnSettingsChanged(object? sender, AppSettings updated)
    {
        _settings = updated;
        _dispatcher.Invoke(() =>
        {
            foreach (var tab in Tabs) tab.ApplyDisplaySettings();
            SecondaryPane?.ApplyDisplaySettings();
        });
    }

    private void OnUndoChanged(object? sender, EventArgs e)
    {
        _dispatcher.Invoke(() =>
        {
            OnPropertyChanged(nameof(CanUndo));
            OnPropertyChanged(nameof(CanRedo));
            OnPropertyChanged(nameof(UndoTooltip));
            OnPropertyChanged(nameof(RedoTooltip));
        });
    }

    public void Dispose()
    {
        _settingsService.SettingsChanged -= OnSettingsChanged;
        _undoService.Changed -= OnUndoChanged;
        foreach (var t in Tabs) t.Dispose();
        SecondaryPane?.Dispose();
    }
}
