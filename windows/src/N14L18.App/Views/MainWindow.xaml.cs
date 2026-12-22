using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;
using N14L18.Core.ViewModels;
using N14L18.Windows;

namespace N14L18.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly ISettingsService _settingsService;
    private readonly WindowsPlatformService _platform;
    private readonly IClipboardService _clipboard;
    private readonly App _app;
    private Point _bookmarkDragStart;
    private SidebarLocation? _draggedBookmark;

    public MainWindow(
        MainViewModel vm,
        ISettingsService settingsService,
        WindowsPlatformService platform,
        IClipboardService clipboard,
        App app)
    {
        InitializeComponent();
        _vm = vm;
        _settingsService = settingsService;
        _platform = platform;
        _clipboard = clipboard;
        _app = app;
        DataContext = vm;

        RestoreGeometry();
        ApplyLayoutVisibility();

        _vm.PropertyChanged += OnVmPropertyChanged;
        SourceInitialized += OnSourceInitialized;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        WindowsPlatformService.ApplyDarkTitleBar(hwnd, _app.IsDarkThemeActive);

        // Listen for USB / drive arrival & removal notifications (WM_DEVICECHANGE)
        var source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0219) // WM_DEVICECHANGE
        {
            int evt = wParam.ToInt32();
            if (evt is 0x8000 or 0x8004) // DBT_DEVICEARRIVAL / DBT_DEVICEREMOVECOMPLETE
            {
                _platform.NotifyDrivesChanged();
            }
        }
        return IntPtr.Zero;
    }

    private void RestoreGeometry()
    {
        var s = _settingsService.Current;
        Width = s.WindowWidth;
        Height = s.WindowHeight;
        if (s.WindowLeft.HasValue && s.WindowTop.HasValue)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = s.WindowLeft.Value;
            Top = s.WindowTop.Value;
        }
        if (s.WindowMaximized) WindowState = WindowState.Maximized;
        SidebarColumn.Width = new GridLength(s.SidebarWidth);
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.IsSidebarCollapsed)
            or nameof(MainViewModel.IsPreviewPaneOpen)
            or nameof(MainViewModel.IsDualPaneOpen))
        {
            ApplyLayoutVisibility();
        }
    }

    private void ApplyLayoutVisibility()
    {
        if (_vm.IsSidebarCollapsed)
        {
            SidebarColumn.Width = new GridLength(0);
            SidebarPanel.Visibility = Visibility.Collapsed;
            SidebarSplitter.Visibility = Visibility.Collapsed;
        }
        else
        {
            SidebarColumn.Width = new GridLength(Math.Max(180, _settingsService.Current.SidebarWidth));
            SidebarPanel.Visibility = Visibility.Visible;
            SidebarSplitter.Visibility = Visibility.Visible;
        }

        PreviewColumn.Width = _vm.IsPreviewPaneOpen
            ? new GridLength(Math.Max(220, _settingsService.Current.PreviewPaneWidth))
            : new GridLength(0);

        if (_vm.IsDualPaneOpen)
        {
            DualPaneSplitterCol.Width = new GridLength(5);
            SecondaryPaneCol.Width = new GridLength(1, GridUnitType.Star);
        }
        else
        {
            DualPaneSplitterCol.Width = new GridLength(0);
            SecondaryPaneCol.Width = new GridLength(0);
        }
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_vm.HasActiveOperations)
        {
            var confirm = MessageBox.Show(
                this,
                "File operations are still running. Closing N14L18 will stop them and may leave partial files in the destination. Close anyway?",
                "Active File Operations",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            foreach (var op in _vm.ActiveOperations) op.RequestCancel();
        }

        var s = _settingsService.Current;
        s.WindowMaximized = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal)
        {
            s.WindowWidth = Width;
            s.WindowHeight = Height;
            s.WindowLeft = Left;
            s.WindowTop = Top;
        }
        if (!_vm.IsSidebarCollapsed && SidebarColumn.Width.Value >= 160)
            s.SidebarWidth = SidebarColumn.Width.Value;
        if (_vm.IsPreviewPaneOpen && PreviewColumn.Width.Value >= 200)
            s.PreviewPaneWidth = PreviewColumn.Width.Value;

        _vm.SaveSessionTabs();
    }

    private FilePaneControl GetActivePaneControl() =>
        ReferenceEquals(_vm.ActivePane, _vm.SecondaryPane) && _vm.IsDualPaneOpen
            ? SecondaryPaneControl
            : PrimaryPaneControl;

    // --- Keyboard Shortcuts (never interfere while typing in a TextBox!) ---
    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool isTyping = Keyboard.FocusedElement is TextBox;
        var mods = Keyboard.Modifiers;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        // Global Escape predictability
        if (key == Key.Escape)
        {
            var paneControl = GetActivePaneControl();
            if (_vm.ActivePane?.IsRenamingItem == true) { paneControl.CancelInlineRename(); e.Handled = true; return; }
            if (_vm.ActivePane?.IsSearching == true) { _vm.ActivePane.CancelSearch(); e.Handled = true; return; }
            paneControl.ExitAddressEditMode();
            return;
        }

        // Ctrl+L / Alt+D focus address bar even from text fields
        if ((mods == ModifierKeys.Control && key == Key.L) || (mods == ModifierKeys.Alt && key == Key.D))
        {
            GetActivePaneControl().FocusAddressBar();
            e.Handled = true;
            return;
        }

        // Ctrl+F focus search
        if (mods == ModifierKeys.Control && key == Key.F)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
            return;
        }

        // Navigation & Tab shortcuts
        if (mods == ModifierKeys.Alt && key == Key.Left) { _vm.BackCommand.Execute(null); e.Handled = true; return; }
        if (mods == ModifierKeys.Alt && key == Key.Right) { _vm.ForwardCommand.Execute(null); e.Handled = true; return; }
        if (mods == ModifierKeys.Alt && key == Key.Up) { _vm.UpCommand.Execute(null); e.Handled = true; return; }
        if (key == Key.F5) { _vm.RefreshCommand.Execute(null); e.Handled = true; return; }
        if (mods == ModifierKeys.Control && key == Key.T) { _vm.NewTabCommand.Execute(null); e.Handled = true; return; }
        if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.T) { _vm.ReopenClosedTabCommand.Execute(null); e.Handled = true; return; }
        if (mods == ModifierKeys.Control && key == Key.W) { _vm.CloseTabCommand.Execute(_vm.SelectedTab); e.Handled = true; return; }
        if (mods == ModifierKeys.Control && key == Key.Tab) { _vm.NextTabCommand.Execute(null); e.Handled = true; return; }
        if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.Tab) { _vm.PreviousTabCommand.Execute(null); e.Handled = true; return; }

        // View shortcuts
        if (mods == ModifierKeys.Control && key == Key.D1 && _vm.ActivePane != null) { _vm.ActivePane.ViewMode = ViewMode.Details; e.Handled = true; return; }
        if (mods == ModifierKeys.Control && key == Key.D2 && _vm.ActivePane != null) { _vm.ActivePane.ViewMode = ViewMode.CompactList; e.Handled = true; return; }
        if (mods == ModifierKeys.Control && key == Key.D3 && _vm.ActivePane != null) { _vm.ActivePane.ViewMode = ViewMode.MediumIcons; e.Handled = true; return; }

        // Guard file shortcuts while user is typing in a TextBox
        if (isTyping) return;

        if (mods == ModifierKeys.Control && key == Key.C) { _vm.CopyCommand.Execute(null); e.Handled = true; }
        else if (mods == ModifierKeys.Control && key == Key.X) { _vm.CutCommand.Execute(null); e.Handled = true; }
        else if (mods == ModifierKeys.Control && key == Key.V) { _vm.PasteCommand.Execute(null); e.Handled = true; }
        else if (mods == ModifierKeys.Control && key == Key.Z) { _vm.UndoCommand.Execute(null); e.Handled = true; }
        else if (mods == ModifierKeys.Control && key == Key.Y) { _vm.RedoCommand.Execute(null); e.Handled = true; }
        else if (mods == ModifierKeys.Control && key == Key.A) { _vm.ActivePane?.SelectAll(); e.Handled = true; }
        else if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.N) { _vm.CreateFolderCommand.Execute(null); e.Handled = true; }
        else if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.C) { _vm.CopyFullPathCommand.Execute(null); e.Handled = true; }
        else if (key == Key.F2) { GetActivePaneControl().BeginInlineRename(); e.Handled = true; }
        else if (key == Key.Delete && mods == ModifierKeys.Shift) { _vm.PermanentDeleteCommand.Execute(null); e.Handled = true; }
        else if (key == Key.Delete && mods == ModifierKeys.None) { _vm.DeleteCommand.Execute(null); e.Handled = true; }
        else if (mods == ModifierKeys.Alt && key == Key.Enter) { _vm.PropertiesCommand.Execute(null); e.Handled = true; }
    }

    // --- Toolbar & Sidebar Handlers ---
    private void OnSearchBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _vm.ActivePane != null)
        {
            _ = _vm.ActivePane.ExecuteSearchAsync();
            e.Handled = true;
        }
    }

    private void OnSearchButtonClick(object sender, RoutedEventArgs e)
    {
        if (_vm.ActivePane != null) _ = _vm.ActivePane.ExecuteSearchAsync();
    }

    private void OnOpenMenuButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.ContextMenu != null)
        {
            btn.ContextMenu.DataContext = DataContext;
            btn.ContextMenu.PlacementTarget = btn;
            btn.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            btn.ContextMenu.IsOpen = true;
        }
    }

    private void OnViewModeMenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is string tag && Enum.TryParse<ViewMode>(tag, out var mode) && _vm.ActivePane != null)
            _vm.ActivePane.ViewMode = mode;
    }

    private void OnSortMenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is string tag && Enum.TryParse<SortColumn>(tag, out var col) && _vm.ActivePane != null)
            _vm.ActivePane.ApplySortToggle(col);
    }

    private void OnSidebarLocationClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string path && _vm.ActivePane != null)
            _ = _vm.ActivePane.NavigateAsync(path);
    }

    private void OnSavedSearchClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is SavedSearch saved && _vm.ActivePane != null)
        {
            _vm.ActivePane.ApplySavedSearch(saved);
            _ = _vm.ActivePane.NavigateAsync(saved.RootPath).ContinueWith(_ =>
            {
                Dispatcher.Invoke(() => _ = _vm.ActivePane.ExecuteSearchAsync());
            });
        }
    }

    private void OnDeleteSavedSearchClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is string id)
            _vm.RemoveSavedSearch(id);
    }

    // --- Bookmark Management & Drag-Reorder ---
    private void OnRenameBookmarkClick(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem mi || mi.Tag is not string id) return;
        var existing = _vm.BookmarkItems.FirstOrDefault(b => b.BookmarkId == id);
        if (existing == null) return;
        var dlg = new PromptDialog("Rename Bookmark", "Enter a new label (does not rename the actual folder):", existing.Label) { Owner = this };
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.ResponseText))
            _vm.RenameBookmark(id, dlg.ResponseText);
    }

    private void OnRemoveBookmarkClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is string id)
            _vm.RemoveBookmark(id);
    }

    private void OnMoveBookmarkUpClick(object sender, RoutedEventArgs e) => ShiftBookmark(sender, -1);
    private void OnMoveBookmarkDownClick(object sender, RoutedEventArgs e) => ShiftBookmark(sender, +1);

    private void ShiftBookmark(object sender, int delta)
    {
        if (sender is not MenuItem mi || mi.Tag is not string id) return;
        var ids = _vm.BookmarkItems.Where(b => b.BookmarkId != null).Select(b => b.BookmarkId!).ToList();
        int idx = ids.IndexOf(id);
        int target = idx + delta;
        if (idx < 0 || target < 0 || target >= ids.Count) return;
        ids.RemoveAt(idx);
        ids.Insert(target, id);
        _vm.ReorderBookmarks(ids);
    }

    private void OnBookmarkMouseDown(object sender, MouseButtonEventArgs e)
    {
        _bookmarkDragStart = e.GetPosition(null);
        _draggedBookmark = (sender as FrameworkElement)?.DataContext as SidebarLocation;
    }

    private void OnBookmarkMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _draggedBookmark?.BookmarkId == null) return;
        Vector diff = _bookmarkDragStart - e.GetPosition(null);
        if (Math.Abs(diff.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(diff.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        DragDrop.DoDragDrop((DependencyObject)sender, new DataObject("N14L18BookmarkId", _draggedBookmark.BookmarkId), DragDropEffects.Move);
    }

    private void OnBookmarkDrop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent("N14L18BookmarkId")) return;
        string draggedId = (string)e.Data.GetData("N14L18BookmarkId");
        var target = (sender as FrameworkElement)?.DataContext as SidebarLocation;
        if (target?.BookmarkId == null || target.BookmarkId == draggedId) return;

        var ids = _vm.BookmarkItems.Where(b => b.BookmarkId != null).Select(b => b.BookmarkId!).ToList();
        int from = ids.IndexOf(draggedId);
        int to = ids.IndexOf(target.BookmarkId);
        if (from < 0 || to < 0) return;
        ids.RemoveAt(from);
        ids.Insert(to, draggedId);
        _vm.ReorderBookmarks(ids);
    }

    // --- Preview & Operations Panel ---
    private void OnPreviewOpenClick(object sender, RoutedEventArgs e)
    {
        string? path = _vm.ActivePane?.CurrentPreview.FilePath;
        if (!string.IsNullOrWhiteSpace(path))
            _platform.OpenWithDefaultApp(path);
    }

    private void OnCancelOperationClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is FileOperationProgress op)
            op.RequestCancel();
    }

    private void OnClearCompletedOpsClick(object sender, RoutedEventArgs e) => _vm.ClearCompletedOperations();

    private void OnToggleOpsPanelClick(object sender, RoutedEventArgs e) =>
        _vm.IsOperationsPanelVisible = !_vm.IsOperationsPanelVisible;
}
