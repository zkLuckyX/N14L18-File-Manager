using System.Collections.ObjectModel;
using N14L18.Core.Formatting;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;
using N14L18.Core.Mvvm;
using N14L18.Core.Validation;

namespace N14L18.Core.ViewModels;

/// <summary>
/// Represents one folder tab / pane with independent navigation history, view mode, sorting,
/// search state, selection state, and safe preview loading.
/// </summary>
public sealed class PaneViewModel : ObservableObject, IDisposable
{
    private readonly IFileSystemService _fileSystem;
    private readonly ISearchService _searchService;
    private readonly IPreviewService _previewService;
    private readonly IThumbnailService? _thumbnailService;
    private readonly IPlatformService _platform;
    private readonly IDispatcherService _dispatcher;
    private readonly ILoggingService? _log;
    private readonly Func<AppSettings> _getSettings;

    private readonly List<string> _backStack = new();
    private readonly List<string> _forwardStack = new();
    private readonly List<FileItem> _allLoadedItems = new();

    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _searchCts;
    private CancellationTokenSource? _previewCts;
    private CancellationTokenSource? _thumbCts;

    private string _currentPath = AppConstants.HomeUri;
    private string _addressText = "Home";
    private string _tabTitle = "Home";
    private ViewMode _viewMode = ViewMode.Details;
    private SortColumn _sortColumn = SortColumn.Name;
    private SortDirection _sortDirection = SortDirection.Ascending;
    private bool _foldersFirst = true;
    private bool _isLoading;
    private bool _isEmpty;
    private bool _hasError;
    private string _errorMessage = string.Empty;
    private string _errorTitle = string.Empty;
    private bool _isHomeView;
    private bool _isThisPcView;
    private bool _isSearchActive;
    private bool _isSearching;
    private string _searchQuery = string.Empty;
    private string _searchExtensionFilter = string.Empty;
    private SearchItemFilter _searchItemFilter = SearchItemFilter.All;
    private string _searchMinSizeKbText = string.Empty;
    private string _searchMaxSizeKbText = string.Empty;
    private DateTime? _searchModifiedAfter;
    private DateTime? _searchModifiedBefore;
    private bool _searchIncludeHidden;
    private bool _searchFileContents;
    private bool _isSearchFiltersOpen;
    private string _searchStatusText = string.Empty;
    private int _selectedCount;
    private long _selectedTotalBytes;
    private bool _isRenamingItem;
    private PreviewContent _currentPreview = new() { Kind = PreviewKind.None };
    private bool _isPreviewLoading;
    private FileItem? _activeItem;

    public PaneViewModel(
        IFileSystemService fileSystem,
        ISearchService searchService,
        IPreviewService previewService,
        IThumbnailService? thumbnailService,
        IPlatformService platform,
        IDispatcherService dispatcher,
        Func<AppSettings> getSettings,
        ILoggingService? log = null)
    {
        _fileSystem = fileSystem;
        _searchService = searchService;
        _previewService = previewService;
        _thumbnailService = thumbnailService;
        _platform = platform;
        _dispatcher = dispatcher;
        _getSettings = getSettings;
        _log = log;

        var s = getSettings();
        _viewMode = s.DefaultViewMode;
        _sortColumn = s.DefaultSortColumn;
        _sortDirection = s.DefaultSortDirection;
        _foldersFirst = s.FoldersFirst;
        _searchIncludeHidden = s.SearchIncludeHiddenByDefault;
    }

    public event EventHandler<string>? PathNavigated;

    public ObservableCollection<FileItem> Items { get; } = new();
    public ObservableCollection<BreadcrumbItem> Breadcrumbs { get; } = new();
    public ObservableCollection<DriveEntry> Drives { get; } = new();
    public ObservableCollection<SidebarLocation> HomeShortcuts { get; } = new();
    public ObservableCollection<string> RecentFolders { get; } = new();
    public ObservableCollection<SearchResultItem> SearchResults { get; } = new();

    public string CurrentPath
    {
        get => _currentPath;
        private set => SetProperty(ref _currentPath, value);
    }

    public string AddressText
    {
        get => _addressText;
        set => SetProperty(ref _addressText, value);
    }

    public string TabTitle
    {
        get => _tabTitle;
        private set => SetProperty(ref _tabTitle, value);
    }

    public ViewMode ViewMode
    {
        get => _viewMode;
        set
        {
            if (SetProperty(ref _viewMode, value))
            {
                OnPropertyChanged(nameof(IsDetailsView));
                OnPropertyChanged(nameof(IsGridView));
                OnPropertyChanged(nameof(IsCompactListView));
                if (IsGridView && _getSettings().EnableThumbnails)
                    _ = LoadThumbnailsLazilyAsync();
            }
        }
    }

    public bool IsDetailsView => ViewMode == ViewMode.Details;
    public bool IsCompactListView => ViewMode == ViewMode.CompactList;
    public bool IsGridView => ViewMode is ViewMode.SmallIcons or ViewMode.MediumIcons or ViewMode.LargeIcons;

    public SortColumn SortColumn
    {
        get => _sortColumn;
        set
        {
            if (SetProperty(ref _sortColumn, value))
                ApplySortingAndFilter();
        }
    }

    public SortDirection SortDirection
    {
        get => _sortDirection;
        set
        {
            if (SetProperty(ref _sortDirection, value))
                ApplySortingAndFilter();
        }
    }

    public bool FoldersFirst
    {
        get => _foldersFirst;
        set
        {
            if (SetProperty(ref _foldersFirst, value))
                ApplySortingAndFilter();
        }
    }

    public bool CanGoBack => _backStack.Count > 0;
    public bool CanGoForward => _forwardStack.Count > 0;
    public bool CanGoUp => !AppConstants.IsVirtualPath(CurrentPath) && _fileSystem.ResolveParentPath(CurrentPath) != null;

    public bool IsLoading
    {
        get => _isLoading;
        private set => SetProperty(ref _isLoading, value);
    }

    public bool IsEmpty
    {
        get => _isEmpty;
        private set => SetProperty(ref _isEmpty, value);
    }

    public bool HasError
    {
        get => _hasError;
        private set => SetProperty(ref _hasError, value);
    }

    public string ErrorTitle
    {
        get => _errorTitle;
        private set => SetProperty(ref _errorTitle, value);
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public bool IsHomeView
    {
        get => _isHomeView;
        private set => SetProperty(ref _isHomeView, value);
    }

    public bool IsThisPcView
    {
        get => _isThisPcView;
        private set => SetProperty(ref _isThisPcView, value);
    }

    public bool IsFolderListingVisible => !IsHomeView && !IsThisPcView && !IsSearchActive && !HasError;

    public bool IsSearchActive
    {
        get => _isSearchActive;
        private set
        {
            if (SetProperty(ref _isSearchActive, value))
                OnPropertyChanged(nameof(IsFolderListingVisible));
        }
    }

    public bool IsSearching
    {
        get => _isSearching;
        private set => SetProperty(ref _isSearching, value);
    }

    public string SearchQuery
    {
        get => _searchQuery;
        set => SetProperty(ref _searchQuery, value);
    }

    public string SearchExtensionFilter
    {
        get => _searchExtensionFilter;
        set => SetProperty(ref _searchExtensionFilter, value);
    }

    public SearchItemFilter SearchItemFilter
    {
        get => _searchItemFilter;
        set => SetProperty(ref _searchItemFilter, value);
    }

    public string SearchMinSizeKbText
    {
        get => _searchMinSizeKbText;
        set => SetProperty(ref _searchMinSizeKbText, value);
    }

    public string SearchMaxSizeKbText
    {
        get => _searchMaxSizeKbText;
        set => SetProperty(ref _searchMaxSizeKbText, value);
    }

    public DateTime? SearchModifiedAfter
    {
        get => _searchModifiedAfter;
        set => SetProperty(ref _searchModifiedAfter, value);
    }

    public DateTime? SearchModifiedBefore
    {
        get => _searchModifiedBefore;
        set => SetProperty(ref _searchModifiedBefore, value);
    }

    public bool SearchIncludeHidden
    {
        get => _searchIncludeHidden;
        set => SetProperty(ref _searchIncludeHidden, value);
    }

    public bool SearchFileContents
    {
        get => _searchFileContents;
        set => SetProperty(ref _searchFileContents, value);
    }

    public bool IsSearchFiltersOpen
    {
        get => _isSearchFiltersOpen;
        set => SetProperty(ref _isSearchFiltersOpen, value);
    }

    public string SearchStatusText
    {
        get => _searchStatusText;
        private set => SetProperty(ref _searchStatusText, value);
    }

    public int ItemCount => IsSearchActive ? SearchResults.Count : Items.Count;

    public int SelectedCount
    {
        get => _selectedCount;
        private set
        {
            if (SetProperty(ref _selectedCount, value))
                OnPropertyChanged(nameof(SelectionSummaryText));
        }
    }

    public long SelectedTotalBytes
    {
        get => _selectedTotalBytes;
        private set
        {
            if (SetProperty(ref _selectedTotalBytes, value))
                OnPropertyChanged(nameof(SelectionSummaryText));
        }
    }

    public string SelectionSummaryText
    {
        get
        {
            if (SelectedCount == 0) return string.Empty;
            return SelectedTotalBytes > 0
                ? $"{SelectedCount} selected ({ByteSizeFormatter.Format(SelectedTotalBytes)})"
                : $"{SelectedCount} selected";
        }
    }

    public bool IsRenamingItem
    {
        get => _isRenamingItem;
        set => SetProperty(ref _isRenamingItem, value);
    }

    public PreviewContent CurrentPreview
    {
        get => _currentPreview;
        private set => SetProperty(ref _currentPreview, value);
    }

    public bool IsPreviewLoading
    {
        get => _isPreviewLoading;
        private set => SetProperty(ref _isPreviewLoading, value);
    }

    public FileItem? ActiveItem
    {
        get => _activeItem;
        set => SetProperty(ref _activeItem, value);
    }

    public async Task NavigateAsync(string targetPath, bool recordHistory = true, IReadOnlyList<string>? selectPathsAfterLoad = null)
    {
        if (string.IsNullOrWhiteSpace(targetPath))
            targetPath = AppConstants.HomeUri;

        string normalized = NormalizeInputPath(targetPath);

        // Cancel in-flight load/search/thumbnails cleanly
        CancelSearch();
        CancelToken(ref _loadCts);
        CancelToken(ref _thumbCts);

        if (recordHistory && !string.Equals(CurrentPath, normalized, StringComparison.OrdinalIgnoreCase))
        {
            _backStack.Add(CurrentPath);
            _forwardStack.Clear();
            RaiseHistoryChanged();
        }

        CurrentPath = normalized;
        HasError = false;
        ErrorTitle = string.Empty;
        ErrorMessage = string.Empty;
        IsEmpty = false;
        IsSearchActive = false;

        UpdateBreadcrumbsAndTitle(normalized);
        RaiseHistoryChanged();

        if (string.Equals(normalized, AppConstants.HomeUri, StringComparison.OrdinalIgnoreCase))
        {
            IsHomeView = true;
            IsThisPcView = false;
            AddressText = "Home";
            RefreshHomeAndDrives();
            OnPropertyChanged(nameof(IsFolderListingVisible));
            OnPropertyChanged(nameof(ItemCount));
            return;
        }

        if (string.Equals(normalized, AppConstants.ThisPcUri, StringComparison.OrdinalIgnoreCase))
        {
            IsHomeView = false;
            IsThisPcView = true;
            AddressText = "This PC";
            RefreshHomeAndDrives();
            OnPropertyChanged(nameof(IsFolderListingVisible));
            OnPropertyChanged(nameof(ItemCount));
            return;
        }

        if (string.Equals(normalized, AppConstants.RecycleBinUri, StringComparison.OrdinalIgnoreCase))
        {
            _platform.OpenRecycleBin();
            if (_backStack.Count > 0)
            {
                string prev = _backStack[^1];
                _backStack.RemoveAt(_backStack.Count - 1);
                await NavigateAsync(prev, recordHistory: false);
            }
            return;
        }

        IsHomeView = false;
        IsThisPcView = false;
        AddressText = normalized;
        OnPropertyChanged(nameof(IsFolderListingVisible));

        var cts = new CancellationTokenSource();
        _loadCts = cts;
        IsLoading = true;

        try
        {
            var settings = _getSettings();
            var list = await _fileSystem.ListDirectoryAsync(
                normalized,
                settings.ShowHiddenFiles,
                settings.ShowSystemFiles,
                settings.ShowFileExtensions,
                cts.Token);

            if (cts.IsCancellationRequested) return;

            _dispatcher.Invoke(() =>
            {
                _allLoadedItems.Clear();
                _allLoadedItems.AddRange(list);
                ApplySortingAndFilter(selectPathsAfterLoad);
                IsEmpty = Items.Count == 0;
                PathNavigated?.Invoke(this, normalized);
            });

            if (IsGridView && settings.EnableThumbnails)
                _ = LoadThumbnailsLazilyAsync();
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer navigation
        }
        catch (UnauthorizedAccessException)
        {
            ShowError("Access Denied", $"You do not have permission to open '{normalized}'.");
        }
        catch (DirectoryNotFoundException)
        {
            ShowError("Folder Unavailable", $"'{normalized}' does not exist, was moved, or the drive/network location is disconnected.");
        }
        catch (IOException ex)
        {
            string msg = ex.HResult == unchecked((int)0x80070020)
                ? "The location is currently in use by another program."
                : ex.Message;
            ShowError("Cannot Open Location", msg);
        }
        catch (Exception ex)
        {
            _log?.Error($"Failed navigating to '{normalized}'.", ex);
            ShowError("Unable to Load Folder", ex.Message);
        }
        finally
        {
            if (_loadCts == cts) IsLoading = false;
            OnPropertyChanged(nameof(ItemCount));
            OnPropertyChanged(nameof(IsFolderListingVisible));
        }
    }

    public async Task GoBackAsync()
    {
        if (_backStack.Count == 0) return;
        string prev = _backStack[^1];
        _backStack.RemoveAt(_backStack.Count - 1);
        _forwardStack.Add(CurrentPath);
        await NavigateAsync(prev, recordHistory: false);
        RaiseHistoryChanged();
    }

    public async Task GoForwardAsync()
    {
        if (_forwardStack.Count == 0) return;
        string next = _forwardStack[^1];
        _forwardStack.RemoveAt(_forwardStack.Count - 1);
        _backStack.Add(CurrentPath);
        await NavigateAsync(next, recordHistory: false);
        RaiseHistoryChanged();
    }

    public async Task GoUpAsync()
    {
        if (AppConstants.IsVirtualPath(CurrentPath)) return;
        string? parent = _fileSystem.ResolveParentPath(CurrentPath);
        if (parent != null)
            await NavigateAsync(parent);
        else
            await NavigateAsync(AppConstants.ThisPcUri);
    }

    public async Task RefreshAsync(IReadOnlyList<string>? preservePaths = null)
    {
        var keep = preservePaths ?? GetSelectedPaths();
        if (IsSearchActive)
        {
            await ExecuteSearchAsync();
            return;
        }
        await NavigateAsync(CurrentPath, recordHistory: false, selectPathsAfterLoad: keep);
    }

    public void RefreshHomeAndDrives()
    {
        var drives = _fileSystem.GetDrives();
        _dispatcher.Invoke(() =>
        {
            Drives.Clear();
            foreach (var d in drives) Drives.Add(d);

            HomeShortcuts.Clear();
            foreach (var kind in Enum.GetValues<KnownFolderKind>())
            {
                string path = _platform.GetKnownFolderPath(kind);
                HomeShortcuts.Add(new SidebarLocation
                {
                    Label = kind.ToString(),
                    Path = path,
                    IconKey = $"Icon{kind}",
                    IsAvailable = !string.IsNullOrEmpty(path) && Directory.Exists(path)
                });
            }
        });
    }

    public void UpdateRecentFolders(IReadOnlyList<string> recent)
    {
        _dispatcher.Invoke(() =>
        {
            RecentFolders.Clear();
            foreach (string path in recent.Take(8))
                RecentFolders.Add(path);
        });
    }

    public void ApplySortToggle(SortColumn column)
    {
        if (SortColumn == column)
            SortDirection = SortDirection == SortDirection.Ascending ? SortDirection.Descending : SortDirection.Ascending;
        else
        {
            _sortColumn = column;
            _sortDirection = column == SortColumn.DateModified ? SortDirection.Descending : SortDirection.Ascending;
            OnPropertyChanged(nameof(SortColumn));
            OnPropertyChanged(nameof(SortDirection));
            ApplySortingAndFilter();
        }
    }

    public void ApplyDisplaySettings()
    {
        var s = _getSettings();
        _foldersFirst = s.FoldersFirst;
        OnPropertyChanged(nameof(FoldersFirst));
        foreach (var item in _allLoadedItems)
            item.RefreshDisplayName(s.ShowFileExtensions);
        ApplySortingAndFilter(GetSelectedPaths());
    }

    private void ApplySortingAndFilter(IReadOnlyList<string>? selectPaths = null)
    {
        IEnumerable<FileItem> query = _allLoadedItems;
        IOrderedEnumerable<FileItem>? ordered = null;

        if (_foldersFirst)
            ordered = query.OrderByDescending(i => i.IsDirectory);

        Func<FileItem, object> keySelector = SortColumn switch
        {
            SortColumn.Type => i => i.TypeDescription,
            SortColumn.Size => i => i.IsDirectory ? -1L : i.Size,
            SortColumn.DateModified => i => i.DateModified ?? DateTime.MinValue,
            _ => i => i.Name
        };

        if (SortColumn is SortColumn.Name or SortColumn.Type)
        {
            var cmp = StringComparer.OrdinalIgnoreCase;
            ordered = ordered != null
                ? (SortDirection == SortDirection.Ascending
                    ? ordered.ThenBy(i => SortColumn == SortColumn.Name ? i.Name : i.TypeDescription, cmp)
                    : ordered.ThenByDescending(i => SortColumn == SortColumn.Name ? i.Name : i.TypeDescription, cmp))
                : (SortDirection == SortDirection.Ascending
                    ? query.OrderBy(i => SortColumn == SortColumn.Name ? i.Name : i.TypeDescription, cmp)
                    : query.OrderByDescending(i => SortColumn == SortColumn.Name ? i.Name : i.TypeDescription, cmp));
        }
        else
        {
            ordered = ordered != null
                ? (SortDirection == SortDirection.Ascending ? ordered.ThenBy(keySelector) : ordered.ThenByDescending(keySelector))
                : (SortDirection == SortDirection.Ascending ? query.OrderBy(keySelector) : query.OrderByDescending(keySelector));
        }

        // Secondary tie-breaker by name
        var sorted = ordered.ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();

        var selectedSet = selectPaths != null && selectPaths.Count > 0
            ? new HashSet<string>(selectPaths, OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
            : null;

        Items.Clear();
        foreach (var item in sorted)
        {
            item.IsSelected = selectedSet != null && selectedSet.Contains(item.FullPath);
            Items.Add(item);
        }

        UpdateSelectionSummary();
        OnPropertyChanged(nameof(ItemCount));
    }

    public async Task ExecuteSearchAsync()
    {
        if (AppConstants.IsVirtualPath(CurrentPath))
        {
            SearchStatusText = "Navigate into a folder or drive before searching.";
            return;
        }

        CancelSearch();
        var cts = new CancellationTokenSource();
        _searchCts = cts;

        long? minBytes = long.TryParse(SearchMinSizeKbText, out long minKb) && minKb >= 0 ? minKb * 1024 : null;
        long? maxBytes = long.TryParse(SearchMaxSizeKbText, out long maxKb) && maxKb >= 0 ? maxKb * 1024 : null;

        var options = new SearchOptions
        {
            RootPath = CurrentPath,
            Query = SearchQuery,
            ExtensionFilter = SearchExtensionFilter,
            ItemFilter = SearchItemFilter,
            MinSizeBytes = minBytes,
            MaxSizeBytes = maxBytes,
            ModifiedAfter = SearchModifiedAfter,
            ModifiedBefore = SearchModifiedBefore?.Date.AddDays(1).AddTicks(-1),
            IncludeHidden = SearchIncludeHidden,
            IncludeSystem = _getSettings().ShowSystemFiles,
            SearchSubfolders = true,
            SearchFileContents = SearchFileContents,
            MaxContentFileSizeBytes = _getSettings().MaxContentSearchSizeBytes,
            FollowSymlinks = _getSettings().FollowSymlinksInRecursiveOps
        };

        _dispatcher.Invoke(() =>
        {
            SearchResults.Clear();
            IsSearchActive = true;
            IsSearching = true;
            HasError = false;
            SearchStatusText = $"Searching in {CurrentPath}...";
            OnPropertyChanged(nameof(ItemCount));
        });

        var batch = new List<SearchResultItem>(64);
        object batchLock = new();
        long lastFlush = Environment.TickCount64;

        void FlushBatch(bool force = false)
        {
            List<SearchResultItem>? toAdd = null;
            lock (batchLock)
            {
                if (batch.Count == 0) return;
                long now = Environment.TickCount64;
                if (!force && batch.Count < 30 && now - lastFlush < 80) return;
                lastFlush = now;
                toAdd = new List<SearchResultItem>(batch);
                batch.Clear();
            }
            _dispatcher.Invoke(() =>
            {
                foreach (var r in toAdd) SearchResults.Add(r);
                OnPropertyChanged(nameof(ItemCount));
            });
        }

        var progress = new Progress<SearchProgress>(p =>
        {
            if (p.IsComplete)
            {
                FlushBatch(force: true);
                string skipped = p.SkippedFolders > 0 ? $" • {p.SkippedFolders} inaccessible/link folder(s) skipped" : string.Empty;
                string limit = p.HitResultLimit ? " (result limit reached)" : string.Empty;
                SearchStatusText = p.WasCancelled
                    ? $"Search cancelled — {p.MatchesFound} match(es) from {p.ItemsScanned:N0} items{skipped}."
                    : $"Found {p.MatchesFound} match(es) in {p.ItemsScanned:N0} items across {p.DirectoriesScanned:N0} folders{skipped}{limit}.";
            }
            else
            {
                SearchStatusText = $"Scanning... {p.MatchesFound} match(es) ({p.ItemsScanned:N0} items scanned)";
            }
        });

        try
        {
            await _searchService.SearchAsync(options, match =>
            {
                lock (batchLock) { batch.Add(match); }
                FlushBatch();
            }, progress, cts.Token);
        }
        catch (OperationCanceledException)
        {
            FlushBatch(force: true);
        }
        finally
        {
            FlushBatch(force: true);
            if (_searchCts == cts) IsSearching = false;
            OnPropertyChanged(nameof(ItemCount));
        }
    }

    public void CancelSearch()
    {
        CancelToken(ref _searchCts);
        IsSearching = false;
    }

    public void ExitSearch()
    {
        CancelSearch();
        IsSearchActive = false;
        SearchStatusText = string.Empty;
        OnPropertyChanged(nameof(IsFolderListingVisible));
        OnPropertyChanged(nameof(ItemCount));
    }

    public async Task LoadPreviewAsync(string? path)
    {
        CancelToken(ref _previewCts);
        if (string.IsNullOrWhiteSpace(path))
        {
            CurrentPreview = new PreviewContent { Kind = PreviewKind.None };
            return;
        }

        var cts = new CancellationTokenSource();
        _previewCts = cts;
        IsPreviewLoading = true;
        try
        {
            var content = await _previewService.LoadPreviewAsync(path, cts.Token);
            if (!cts.IsCancellationRequested)
                CurrentPreview = content;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            CurrentPreview = new PreviewContent
            {
                Kind = PreviewKind.Unsupported,
                FilePath = path,
                Title = Path.GetFileName(path),
                NoticeMessage = $"Preview unavailable: {ex.Message}"
            };
        }
        finally
        {
            if (_previewCts == cts) IsPreviewLoading = false;
        }
    }

    private async Task LoadThumbnailsLazilyAsync()
    {
        if (_thumbnailService == null || !_getSettings().EnableThumbnails) return;
        CancelToken(ref _thumbCts);
        var cts = new CancellationTokenSource();
        _thumbCts = cts;

        var candidates = Items.Where(i => i.IsImageFile && i.ThumbnailBytes == null).Take(250).ToList();
        if (candidates.Count == 0) return;

        using var sem = new SemaphoreSlim(3);
        var tasks = candidates.Select(async item =>
        {
            await sem.WaitAsync(cts.Token);
            try
            {
                if (cts.IsCancellationRequested) return;
                byte[]? bytes = await _thumbnailService.GetThumbnailAsync(item.FullPath, 128, cts.Token);
                if (bytes != null && !cts.IsCancellationRequested)
                {
                    _dispatcher.Invoke(() => item.ThumbnailBytes = bytes);
                }
            }
            catch (OperationCanceledException) { }
            catch { }
            finally
            {
                sem.Release();
            }
        });

        try { await Task.WhenAll(tasks); } catch (OperationCanceledException) { }
    }

    public IReadOnlyList<FileItem> GetSelectedItems() => Items.Where(i => i.IsSelected).ToList();

    public IReadOnlyList<string> GetSelectedPaths() => Items.Where(i => i.IsSelected).Select(i => i.FullPath).ToList();

    public void SelectAll()
    {
        foreach (var item in Items) item.IsSelected = true;
        UpdateSelectionSummary();
    }

    public void InvertSelection()
    {
        foreach (var item in Items) item.IsSelected = !item.IsSelected;
        UpdateSelectionSummary();
    }

    public void UpdateSelectionSummary()
    {
        int count = 0;
        long bytes = 0;
        foreach (var item in Items)
        {
            if (!item.IsSelected) continue;
            count++;
            if (!item.IsDirectory) bytes += item.Size;
        }
        SelectedCount = count;
        SelectedTotalBytes = bytes;
    }

    public SavedSearch CreateSavedSearch(string name)
    {
        long? minBytes = long.TryParse(SearchMinSizeKbText, out long minKb) && minKb >= 0 ? minKb * 1024 : null;
        long? maxBytes = long.TryParse(SearchMaxSizeKbText, out long maxKb) && maxKb >= 0 ? maxKb * 1024 : null;
        return new SavedSearch
        {
            Name = name,
            RootPath = CurrentPath,
            Query = SearchQuery,
            ExtensionFilter = SearchExtensionFilter,
            ItemFilter = SearchItemFilter,
            IncludeHidden = SearchIncludeHidden,
            SearchFileContents = SearchFileContents,
            MinSizeBytes = minBytes,
            MaxSizeBytes = maxBytes,
            ModifiedAfter = SearchModifiedAfter,
            ModifiedBefore = SearchModifiedBefore
        };
    }

    public void ApplySavedSearch(SavedSearch saved)
    {
        SearchQuery = saved.Query;
        SearchExtensionFilter = saved.ExtensionFilter;
        SearchItemFilter = saved.ItemFilter;
        SearchIncludeHidden = saved.IncludeHidden;
        SearchFileContents = saved.SearchFileContents;
        SearchMinSizeKbText = saved.MinSizeBytes.HasValue ? (saved.MinSizeBytes.Value / 1024).ToString() : string.Empty;
        SearchMaxSizeKbText = saved.MaxSizeBytes.HasValue ? (saved.MaxSizeBytes.Value / 1024).ToString() : string.Empty;
        SearchModifiedAfter = saved.ModifiedAfter;
        SearchModifiedBefore = saved.ModifiedBefore;
    }

    private void UpdateBreadcrumbsAndTitle(string path)
    {
        _dispatcher.Invoke(() =>
        {
            Breadcrumbs.Clear();
            foreach (var bc in PathValidator.BuildBreadcrumbs(path))
                Breadcrumbs.Add(bc);
        });

        if (string.Equals(path, AppConstants.HomeUri, StringComparison.OrdinalIgnoreCase)) TabTitle = "Home";
        else if (string.Equals(path, AppConstants.ThisPcUri, StringComparison.OrdinalIgnoreCase)) TabTitle = "This PC";
        else
        {
            string trimmed = path.TrimEnd('\\', '/');
            string leaf = Path.GetFileName(trimmed);
            TabTitle = string.IsNullOrEmpty(leaf) ? path : leaf;
        }
    }

    private static string NormalizeInputPath(string raw)
    {
        string trimmed = raw.Trim().Trim('"');
        if (string.Equals(trimmed, "Home", StringComparison.OrdinalIgnoreCase) || string.Equals(trimmed, AppConstants.HomeUri, StringComparison.OrdinalIgnoreCase))
            return AppConstants.HomeUri;
        if (string.Equals(trimmed, "This PC", StringComparison.OrdinalIgnoreCase) || string.Equals(trimmed, AppConstants.ThisPcUri, StringComparison.OrdinalIgnoreCase))
            return AppConstants.ThisPcUri;
        if (string.Equals(trimmed, AppConstants.RecycleBinUri, StringComparison.OrdinalIgnoreCase))
            return AppConstants.RecycleBinUri;
        if (trimmed.Length == 2 && char.IsLetter(trimmed[0]) && trimmed[1] == ':')
            return trimmed + @"\";
        return Environment.ExpandEnvironmentVariables(trimmed);
    }

    private void ShowError(string title, string message)
    {
        _dispatcher.Invoke(() =>
        {
            _allLoadedItems.Clear();
            Items.Clear();
            HasError = true;
            ErrorTitle = title;
            ErrorMessage = message;
            OnPropertyChanged(nameof(IsFolderListingVisible));
        });
    }

    private void RaiseHistoryChanged()
    {
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        OnPropertyChanged(nameof(CanGoUp));
    }

    private static void CancelToken(ref CancellationTokenSource? cts)
    {
        if (cts == null) return;
        try { cts.Cancel(); } catch { }
        try { cts.Dispose(); } catch { }
        cts = null;
    }

    public void Dispose()
    {
        CancelToken(ref _loadCts);
        CancelToken(ref _searchCts);
        CancelToken(ref _previewCts);
        CancelToken(ref _thumbCts);
    }
}
