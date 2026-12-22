using System.Collections.Specialized;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using N14L18.Core;
using N14L18.Core.Models;
using N14L18.Core.ViewModels;

namespace N14L18.App.Views;

public partial class FilePaneControl : UserControl
{
    public static readonly DependencyProperty MainViewModelProperty =
        DependencyProperty.Register(nameof(MainViewModel), typeof(MainViewModel), typeof(FilePaneControl));

    public static readonly DependencyProperty IsSecondaryPaneProperty =
        DependencyProperty.Register(nameof(IsSecondaryPane), typeof(bool), typeof(FilePaneControl));

    private Point _dragStartPoint;
    private bool _isEditingAddress;
    private FileItem? _renamingItem;

    public FilePaneControl()
    {
        InitializeComponent();
        SearchItemFilterCombo.ItemsSource = Enum.GetValues<SearchItemFilter>();
    }

    public MainViewModel? MainViewModel
    {
        get => (MainViewModel?)GetValue(MainViewModelProperty);
        set => SetValue(MainViewModelProperty, value);
    }

    public bool IsSecondaryPane
    {
        get => (bool)GetValue(IsSecondaryPaneProperty);
        set => SetValue(IsSecondaryPaneProperty, value);
    }

    private PaneViewModel? Pane => DataContext as PaneViewModel;

    public void FocusAddressBar()
    {
        _isEditingAddress = true;
        BreadcrumbBorder.Visibility = Visibility.Collapsed;
        AddressBox.Visibility = Visibility.Visible;
        AddressBox.Focus();
        AddressBox.SelectAll();
    }

    public void ExitAddressEditMode()
    {
        if (!_isEditingAddress) return;
        _isEditingAddress = false;
        AddressBox.Visibility = Visibility.Collapsed;
        BreadcrumbBorder.Visibility = Visibility.Visible;
    }

    public void BeginInlineRename()
    {
        var item = Pane?.GetSelectedItems().FirstOrDefault();
        if (item == null || Pane == null) return;

        if (!Pane.IsDetailsView)
        {
            var dlg = new PromptDialog("Rename", $"Enter a new name for \"{item.Name}\":", item.Name)
            {
                Owner = Window.GetWindow(this)
            };
            if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.ResponseText) && MainViewModel != null)
            {
                _ = MainViewModel.RenameItemAsync(item, dlg.ResponseText.Trim());
            }
            return;
        }

        if (_renamingItem != null) _renamingItem.IsRenaming = false;

        _renamingItem = item;
        item.RenameText = item.Name;
        item.IsRenaming = true;
        Pane.IsRenamingItem = true;
    }

    public void CancelInlineRename()
    {
        if (_renamingItem == null) return;
        _renamingItem.IsRenaming = false;
        _renamingItem = null;
        if (Pane != null) Pane.IsRenamingItem = false;
    }

    private void OnPaneGotFocus(object sender, RoutedEventArgs e)
    {
        MainViewModel?.SetPaneFocus(IsSecondaryPane);
    }

    private void OnBreadcrumbAreaClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource == BreadcrumbBorder || e.OriginalSource is ScrollViewer)
            FocusAddressBar();
    }

    private void OnBreadcrumbSegmentClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string path && Pane != null)
            _ = Pane.NavigateAsync(path);
    }

    private void OnAddressBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Pane != null)
        {
            string target = AddressBox.Text;
            ExitAddressEditMode();
            _ = Pane.NavigateAsync(target);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            ExitAddressEditMode();
            e.Handled = true;
        }
    }

    private void OnAddressBoxLostFocus(object sender, RoutedEventArgs e)
    {
        ExitAddressEditMode();
    }

    private void OnGoAddressClick(object sender, RoutedEventArgs e)
    {
        if (Pane == null) return;
        string target = _isEditingAddress ? AddressBox.Text : Pane.CurrentPath;
        ExitAddressEditMode();
        _ = Pane.NavigateAsync(target);
    }

    private void OnPinFolderClick(object sender, RoutedEventArgs e)
    {
        if (Pane != null && !AppConstants.IsVirtualPath(Pane.CurrentPath))
            MainViewModel?.PinBookmark(Pane.CurrentPath);
    }

    private void OnShortcutTileClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string path && Pane != null)
            _ = Pane.NavigateAsync(path);
    }

    private void OnClearRecentClick(object sender, RoutedEventArgs e)
    {
        MainViewModel?.ClearRecentLocationsCommand.Execute(null);
    }

    private void OnDriveOpenClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is string path && Pane != null)
            _ = Pane.NavigateAsync(path);
    }

    private void OnDrivePropertiesClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is string path)
            MainViewModel?.ShowPropertiesForPath(path);
    }

    private void OnColumnHeaderClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not GridViewColumnHeader header || header.Column == null || Pane == null)
            return;
        string label = header.Column.Header?.ToString() ?? string.Empty;
        SortColumn col = label switch
        {
            "Type" => SortColumn.Type,
            "Size" => SortColumn.Size,
            "Date Modified" => SortColumn.DateModified,
            _ => SortColumn.Name
        };
        Pane.ApplySortToggle(col);
    }

    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (e.OriginalSource is DependencyObject dep && FindAncestor<ListViewItem>(dep) == null && FindAncestor<ListBoxItem>(dep) == null)
            return;

        if (Pane?.GetSelectedItems().FirstOrDefault() is FileItem item)
        {
            MainViewModel?.OpenItem(item, newTab: Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
            e.Handled = true;
        }
    }

    private void OnListMouseDown(object sender, MouseButtonEventArgs e)
    {
        // Middle-click a folder to open it in a new tab
        if (e.ChangedButton == MouseButton.Middle && e.OriginalSource is DependencyObject dep)
        {
            var itemContainer = FindAncestor<ListViewItem>(dep) ?? (FrameworkElement?)FindAncestor<ListBoxItem>(dep);
            if (itemContainer?.DataContext is FileItem file && file.IsDirectory)
            {
                MainViewModel?.OpenItem(file, newTab: true);
                e.Handled = true;
            }
        }
    }

    private void OnFileSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Pane == null) return;
        Pane.UpdateSelectionSummary();
        var selected = Pane.GetSelectedItems().FirstOrDefault();
        Pane.ActiveItem = selected;
        if (MainViewModel?.IsPreviewPaneOpen == true)
            _ = Pane.LoadPreviewAsync(selected?.FullPath);
    }

    private void OnFileListKeyDown(object sender, KeyEventArgs e)
    {
        if (Pane == null || Pane.IsRenamingItem) return;
        if (e.Key == Key.Enter)
        {
            var item = Pane.GetSelectedItems().FirstOrDefault();
            if (item != null)
            {
                MainViewModel?.OpenItem(item, newTab: Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
                e.Handled = true;
            }
        }
    }

    private void OnInlineRenameVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is TextBox tb && tb.Visibility == Visibility.Visible)
        {
            tb.Focus();
            string txt = tb.Text;
            int dot = txt.LastIndexOf('.');
            bool isDir = (tb.DataContext as FileItem)?.IsDirectory ?? false;
            if (!isDir && dot > 0) tb.Select(0, dot);
            else tb.SelectAll();
        }
    }

    private async void OnInlineRenameKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox tb || tb.DataContext is not FileItem item) return;
        if (e.Key == Key.Enter)
        {
            string newName = tb.Text.Trim();
            CancelInlineRename();
            if (!string.IsNullOrEmpty(newName) && MainViewModel != null)
                await MainViewModel.RenameItemAsync(item, newName);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CancelInlineRename();
            e.Handled = true;
        }
    }

    private void OnInlineRenameLostFocus(object sender, RoutedEventArgs e)
    {
        CancelInlineRename();
    }

    // --- Drag and Drop (Explorer-compatible Copy vs Move) ---
    private void OnDragPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(null);
    }

    private void OnDragPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || Pane == null || Pane.IsRenamingItem) return;
        if (e.OriginalSource is DependencyObject src && src is TextBox) return;

        Point current = e.GetPosition(null);
        Vector diff = _dragStartPoint - current;
        if (Math.Abs(diff.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(diff.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        var paths = Pane.GetSelectedPaths();
        if (paths.Count == 0) return;

        var data = new DataObject();
        var col = new StringCollection();
        foreach (string p in paths) col.Add(p);
        data.SetFileDropList(col);
        DragDrop.DoDragDrop(this, data, DragDropEffects.Copy | DragDropEffects.Move);
    }

    private void OnPaneDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && Pane != null && !AppConstants.IsVirtualPath(Pane.CurrentPath))
        {
            e.Effects = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)
                ? DragDropEffects.Move
                : DragDropEffects.Copy;
            PaneBorder.BorderBrush = (Brush)FindResource("AccentBrush");
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void OnPaneDragLeave(object sender, DragEventArgs e)
    {
        PaneBorder.BorderBrush = Brushes.Transparent;
    }

    private async void OnPaneDrop(object sender, DragEventArgs e)
    {
        PaneBorder.BorderBrush = Brushes.Transparent;
        if (Pane == null || AppConstants.IsVirtualPath(Pane.CurrentPath) || MainViewModel == null) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            bool isMove = e.KeyStates.HasFlag(DragDropKeyStates.ShiftKey);
            await MainViewModel.ExecuteTransferOperationAsync(files, Pane.CurrentPath, isMove);
        }
        e.Handled = true;
    }

    private void OnItemDragOver(object sender, DragEventArgs e)
    {
        if (sender is ListViewItem lvi && lvi.DataContext is FileItem item && item.IsDirectory && e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? DragDropEffects.Move : DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private async void OnItemDrop(object sender, DragEventArgs e)
    {
        PaneBorder.BorderBrush = Brushes.Transparent;
        if (sender is ListViewItem lvi && lvi.DataContext is FileItem item && item.IsDirectory && MainViewModel != null)
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            {
                bool isMove = e.KeyStates.HasFlag(DragDropKeyStates.ShiftKey);
                await MainViewModel.ExecuteTransferOperationAsync(files, item.FullPath, isMove);
                e.Handled = true;
            }
        }
    }

    // --- Search Handlers ---
    private void OnRunSearchClick(object sender, RoutedEventArgs e)
    {
        if (Pane != null) _ = Pane.ExecuteSearchAsync();
    }

    private void OnSaveSearchClick(object sender, RoutedEventArgs e) => MainViewModel?.SaveCurrentSearch();
    private void OnCancelSearchClick(object sender, RoutedEventArgs e) => Pane?.CancelSearch();
    private void OnExitSearchClick(object sender, RoutedEventArgs e) => Pane?.ExitSearch();

    private void OnSearchResultDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SearchResultsView.SelectedItem is SearchResultItem res)
            MainViewModel?.OpenItem(res.Item);
    }

    private void OnSearchCtxOpenClick(object sender, RoutedEventArgs e)
    {
        if (SearchResultsView.SelectedItem is SearchResultItem res)
            MainViewModel?.OpenItem(res.Item);
    }

    private void OnSearchCtxOpenFolderClick(object sender, RoutedEventArgs e)
    {
        if (SearchResultsView.SelectedItem is SearchResultItem res && Pane != null)
            _ = Pane.NavigateAsync(res.FolderPath, selectPathsAfterLoad: [res.FullPath]);
    }

    private void OnSearchCtxCopyPathClick(object sender, RoutedEventArgs e)
    {
        if (SearchResultsView.SelectedItem is SearchResultItem res)
            try { Clipboard.SetText(res.FullPath); } catch { }
    }

    private void OnSearchCtxPropertiesClick(object sender, RoutedEventArgs e)
    {
        if (SearchResultsView.SelectedItem is SearchResultItem res)
            MainViewModel?.ShowPropertiesForPath(res.FullPath);
    }

    // --- Context Menu Handlers ---
    private void OnEmptyMenuOpened(object sender, RoutedEventArgs e)
    {
        try { CtxEmptyPasteItem.IsEnabled = Clipboard.ContainsFileDropList(); }
        catch { CtxEmptyPasteItem.IsEnabled = false; }
    }

    private void OnItemContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not ListViewItem lvi || lvi.DataContext is not FileItem item || lvi.ContextMenu == null) return;
        foreach (var obj in lvi.ContextMenu.Items)
        {
            if (obj is not MenuItem mi) continue;
            string hdr = mi.Header?.ToString() ?? string.Empty;
            if (hdr == "Open in New Tab") mi.Visibility = item.IsDirectory ? Visibility.Visible : Visibility.Collapsed;
            else if (hdr is "Extract Here" or "Extract to Folder...") mi.Visibility = item.IsArchiveZip ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void OnCtxRefreshClick(object sender, RoutedEventArgs e) => MainViewModel?.RefreshCommand.Execute(null);
    private void OnCtxNewFolderClick(object sender, RoutedEventArgs e) => MainViewModel?.CreateFolderCommand.Execute(null);
    private void OnCtxNewTextFileClick(object sender, RoutedEventArgs e) => MainViewModel?.CreateTextFileCommand.Execute(null);
    private void OnCtxPasteClick(object sender, RoutedEventArgs e) => MainViewModel?.PasteCommand.Execute(null);
    private void OnCtxSortClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is string tag && Enum.TryParse<SortColumn>(tag, out var col) && Pane != null)
            Pane.ApplySortToggle(col);
    }
    private void OnCtxViewClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is string tag && Enum.TryParse<ViewMode>(tag, out var mode) && Pane != null)
            Pane.ViewMode = mode;
    }
    private void OnCtxOpenCmdClick(object sender, RoutedEventArgs e) => MainViewModel?.OpenCmdHereCommand.Execute(null);
    private void OnCtxOpenPowerShellClick(object sender, RoutedEventArgs e) => MainViewModel?.OpenPowerShellHereCommand.Execute(null);
    private void OnCtxShowInExplorerClick(object sender, RoutedEventArgs e) => MainViewModel?.ShowInExplorerCommand.Execute(null);
    private void OnCtxFolderPropertiesClick(object sender, RoutedEventArgs e) => MainViewModel?.PropertiesCommand.Execute(null);

    private void OnItemCtxOpenClick(object sender, RoutedEventArgs e)
    {
        if (Pane?.GetSelectedItems().FirstOrDefault() is FileItem item) MainViewModel?.OpenItem(item);
    }
    private void OnItemCtxOpenNewTabClick(object sender, RoutedEventArgs e)
    {
        if (Pane?.GetSelectedItems().FirstOrDefault() is FileItem item && item.IsDirectory) MainViewModel?.OpenItem(item, newTab: true);
    }
    private void OnItemCtxCutClick(object sender, RoutedEventArgs e) => MainViewModel?.CutCommand.Execute(null);
    private void OnItemCtxCopyClick(object sender, RoutedEventArgs e) => MainViewModel?.CopyCommand.Execute(null);
    private void OnItemCtxRenameClick(object sender, RoutedEventArgs e) => BeginInlineRename();
    private void OnItemCtxDeleteClick(object sender, RoutedEventArgs e) => MainViewModel?.DeleteCommand.Execute(null);
    private void OnItemCtxPermanentDeleteClick(object sender, RoutedEventArgs e) => MainViewModel?.PermanentDeleteCommand.Execute(null);
    private void OnItemCtxCopyPathClick(object sender, RoutedEventArgs e) => MainViewModel?.CopyFullPathCommand.Execute(null);
    private void OnItemCtxCopyNameClick(object sender, RoutedEventArgs e) => MainViewModel?.CopyFileNameCommand.Execute(null);
    private void OnItemCtxBatchRenameClick(object sender, RoutedEventArgs e) => MainViewModel?.OpenBatchRenameCommand.Execute(null);
    private void OnItemCtxCreateZipClick(object sender, RoutedEventArgs e) => MainViewModel?.CreateZipCommand.Execute(null);
    private void OnItemCtxExtractHereClick(object sender, RoutedEventArgs e) => MainViewModel?.ExtractZipHereCommand.Execute(null);
    private void OnItemCtxExtractToFolderClick(object sender, RoutedEventArgs e) => MainViewModel?.ExtractZipToFolderCommand.Execute(null);
    private void OnItemCtxShowInExplorerClick(object sender, RoutedEventArgs e) => MainViewModel?.ShowInExplorerCommand.Execute(null);
    private void OnItemCtxPropertiesClick(object sender, RoutedEventArgs e) => MainViewModel?.PropertiesCommand.Execute(null);

    private void OnRetryClick(object sender, RoutedEventArgs e) => Pane?.RefreshAsync();
    private void OnGoHomeClick(object sender, RoutedEventArgs e) => Pane?.NavigateAsync(AppConstants.HomeUri);

    private static T? FindAncestor<T>(DependencyObject current) where T : DependencyObject
    {
        DependencyObject? node = current;
        while (node != null)
        {
            if (node is T target) return target;
            node = VisualTreeHelper.GetParent(node);
        }
        return null;
    }
}
