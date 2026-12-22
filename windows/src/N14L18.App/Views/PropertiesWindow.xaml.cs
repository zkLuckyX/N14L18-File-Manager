using System.IO;
using System.Windows;
using System.Windows.Media;
using N14L18.Core.Formatting;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;

namespace N14L18.App.Views;

public partial class PropertiesWindow : Window
{
    private readonly string _path;
    private readonly IFileSystemService _fileSystem;
    private readonly IFolderSizeService _folderSize;
    private readonly IPlatformService _platform;
    private CancellationTokenSource? _calcCts;
    private bool _isDrive;

    public PropertiesWindow(string path, IFileSystemService fileSystem, IFolderSizeService folderSize, IPlatformService platform)
    {
        InitializeComponent();
        App.ApplyTitleBarTheme(this);
        _path = path;
        _fileSystem = fileSystem;
        _folderSize = folderSize;
        _platform = platform;

        Closing += (_, _) => _calcCts?.Cancel();
        LoadInfo();
    }

    private void LoadInfo()
    {
        try
        {
            ItemPropertiesInfo info = _fileSystem.GetItemProperties(_path, _platform);
            Title = $"{info.Name} Properties — N14L18";
            ItemNameText.Text = info.Name;
            ItemTypeText.Text = info.TypeDescription;
            PathText.Text = info.FullPath;

            if (info.Drive != null)
            {
                _isDrive = true;
                ItemIcon.Data = (Geometry)FindResource("IconDrive");
                SizeLabel.Text = "Capacity:";
                SizeText.Text = ByteSizeFormatter.FormatExact(info.Drive.TotalBytes);
                CreatedLabel.Visibility = CreatedText.Visibility = Visibility.Collapsed;
                ModifiedLabel.Visibility = ModifiedText.Visibility = Visibility.Collapsed;
                AccessedLabel.Visibility = AccessedText.Visibility = Visibility.Collapsed;
                AttributesPanel.Visibility = Visibility.Collapsed;
                ApplyBtn.Visibility = Visibility.Collapsed;
                DriveCapacityPanel.Visibility = Visibility.Visible;
                DriveFileSystemText.Text = $"File system: {(string.IsNullOrEmpty(info.Drive.FileSystem) ? "Unknown" : info.Drive.FileSystem)} • Type: {info.Drive.Category}";
                DriveBar.Value = info.Drive.UsedFraction * 100.0;
                DriveCapacityDetailText.Text = $"Used: {ByteSizeFormatter.Format(info.Drive.UsedBytes)} • Free: {ByteSizeFormatter.Format(info.Drive.FreeBytes)}";
                return;
            }

            ItemIcon.Data = (Geometry)FindResource(info.IsDirectory ? "IconFolder" : "IconFile");
            if (info.IsDirectory) ItemIcon.Fill = (Brush)FindResource("FolderIconBrush");

            CreatedText.Text = info.Created?.ToString("yyyy-MM-dd HH:mm:ss") ?? "Unavailable";
            ModifiedText.Text = info.Modified?.ToString("yyyy-MM-dd HH:mm:ss") ?? "Unavailable";
            AccessedText.Text = info.Accessed?.ToString("yyyy-MM-dd HH:mm:ss") ?? "Unavailable";
            ReadOnlyCheck.IsChecked = info.IsReadOnly;
            HiddenCheck.IsChecked = info.IsHidden;
            SystemBadge.Visibility = info.IsSystem ? Visibility.Visible : Visibility.Collapsed;

            if (!info.IsDirectory)
            {
                SizeText.Text = ByteSizeFormatter.FormatExact(info.ExactBytes);
                if (!string.IsNullOrWhiteSpace(info.OpensWith))
                {
                    OpensWithLabel.Visibility = OpensWithText.Visibility = Visibility.Visible;
                    OpensWithText.Text = info.OpensWith;
                }
            }
            else
            {
                ContainsLabel.Visibility = ContainsText.Visibility = Visibility.Visible;
                StartFolderSizeCalculation();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not read properties: {ex.Message}", "Properties", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void StartFolderSizeCalculation()
    {
        _calcCts = new CancellationTokenSource();
        CancelCalcBtn.Visibility = Visibility.Visible;
        SizeText.Text = "Calculating...";
        ContainsText.Text = "Scanning...";

        var progress = new Progress<FolderSizeStats>(s =>
        {
            SizeText.Text = ByteSizeFormatter.FormatExact(s.TotalBytes) + (s.WasCancelled ? " (cancelled)" : string.Empty);
            ContainsText.Text = $"{s.FileCount:N0} files, {s.FolderCount:N0} folders" + (s.SkippedFolders > 0 ? $" ({s.SkippedFolders} skipped)" : string.Empty);
        });

        try
        {
            await _folderSize.CalculateFolderStatsAsync(_path, followSymlinks: false, progress, _calcCts.Token);
        }
        catch (OperationCanceledException)
        {
            SizeText.Text += " (cancelled)";
        }
        finally
        {
            CancelCalcBtn.Visibility = Visibility.Collapsed;
            _calcCts?.Dispose();
            _calcCts = null;
        }
    }

    private void OnCancelCalcClick(object sender, RoutedEventArgs e) => _calcCts?.Cancel();

    private void OnCopyPathClick(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(_path); } catch { }
    }

    private void OnOpenContainingClick(object sender, RoutedEventArgs e)
    {
        string target = Directory.Exists(_path) ? _path : (Path.GetDirectoryName(_path) ?? _path);
        _platform.ShowInExplorer(target);
    }

    private void OnApplyAttributesClick(object sender, RoutedEventArgs e)
    {
        if (_isDrive) return;
        try
        {
            _fileSystem.SetAttributes(_path, ReadOnlyCheck.IsChecked == true, HiddenCheck.IsChecked == true);
            MessageBox.Show(this, "Attributes updated.", "Properties", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not update attributes: {ex.Message}", "Properties", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
