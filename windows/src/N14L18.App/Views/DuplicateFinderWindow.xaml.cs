using System.IO;
using System.Windows;
using Microsoft.Win32;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;

namespace N14L18.App.Views;

public partial class DuplicateFinderWindow : Window
{
    private readonly IDuplicateFinderService _finder;
    private readonly IFileOperationService _fileOps;
    private readonly IPlatformService _platform;
    private readonly ISettingsService _settings;
    private readonly Action _onChanged;
    private CancellationTokenSource? _cts;
    private List<DuplicateGroup> _groups = new();

    public DuplicateFinderWindow(
        string initialPath,
        IDuplicateFinderService finder,
        IFileOperationService fileOps,
        IPlatformService platform,
        ISettingsService settings,
        Action onChanged)
    {
        InitializeComponent();
        App.ApplyTitleBarTheme(this);
        _finder = finder;
        _fileOps = fileOps;
        _platform = platform;
        _settings = settings;
        _onChanged = onChanged;
        FolderBox.Text = initialPath;
        Closing += (_, _) => _cts?.Cancel();
    }

    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Select Folder to Scan for Duplicates", InitialDirectory = Directory.Exists(FolderBox.Text) ? FolderBox.Text : string.Empty };
        if (dlg.ShowDialog(this) == true)
            FolderBox.Text = dlg.FolderName;
    }

    private async void OnScanClick(object sender, RoutedEventArgs e)
    {
        string target = FolderBox.Text.Trim();
        if (!Directory.Exists(target))
        {
            MessageBox.Show(this, "Please select a valid folder to scan.", "Duplicate Finder", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        ScanBtn.IsEnabled = false;
        CancelScanBtn.IsEnabled = true;
        DeleteSelectedBtn.IsEnabled = false;
        GroupsControl.ItemsSource = null;
        StatusText.Text = "Scanning files by size...";

        var progress = new Progress<DuplicateScanProgress>(p =>
        {
            if (p.IsComplete)
                StatusText.Text = p.WasCancelled ? "Scan cancelled." : $"Scanned {p.FilesEnumerated:N0} files; hashed {p.FilesHashed:N0} candidates.";
            else
                StatusText.Text = $"Hashing {p.FilesHashed}/{p.TotalFilesToHash}: {p.CurrentFile}";
        });

        try
        {
            var found = await _finder.FindDuplicatesAsync(target, _settings.Current.ShowHiddenFiles, _settings.Current.FollowSymlinksInRecursiveOps, progress, _cts.Token);
            _groups = found.ToList();
            GroupsControl.ItemsSource = _groups;
            DeleteSelectedBtn.IsEnabled = _groups.Count > 0;
            StatusText.Text = _groups.Count == 0
                ? "No duplicate files found."
                : $"Found {_groups.Count} duplicate group(s). Select the copies you want to move to the Recycle Bin.";
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "Scan cancelled.";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Scan error: {ex.Message}";
        }
        finally
        {
            ScanBtn.IsEnabled = true;
            CancelScanBtn.IsEnabled = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => _cts?.Cancel();

    private async void OnDeleteSelectedClick(object sender, RoutedEventArgs e)
    {
        var selected = _groups.SelectMany(g => g.Files).Where(f => f.IsSelectedForRemoval).Select(f => f.FullPath).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Check at least one duplicate file to remove.", "Duplicate Finder", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (new ConfirmDeleteDialog(selected, isPermanent: false) { Owner = this }.ShowDialog() != true)
            return;

        var prog = new FileOperationProgress { Kind = FileOperationKind.DeleteToRecycleBin, Title = "Moving duplicates to Recycle Bin" };
        var res = await _fileOps.DeleteToRecycleBinAsync(selected, _platform, prog);
        _onChanged();

        var deletedSet = new HashSet<string>(res.CreatedOrTargetPaths, StringComparer.OrdinalIgnoreCase);
        foreach (var g in _groups)
            g.Files.RemoveAll(f => deletedSet.Contains(f.FullPath));
        _groups.RemoveAll(g => g.Files.Count < 2);
        GroupsControl.ItemsSource = null;
        GroupsControl.ItemsSource = _groups;
        StatusText.Text = res.SummaryMessage;
    }
}
