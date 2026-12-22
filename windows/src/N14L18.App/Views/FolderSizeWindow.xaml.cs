using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using N14L18.Core.Formatting;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;

namespace N14L18.App.Views;

public partial class FolderSizeWindow : Window
{
    private readonly IFolderSizeService _service;
    private readonly Action<string> _onNavigate;
    private CancellationTokenSource? _cts;

    public FolderSizeWindow(string initialPath, IFolderSizeService service, Action<string> onNavigate)
    {
        InitializeComponent();
        App.ApplyTitleBarTheme(this);
        _service = service;
        _onNavigate = onNavigate;
        FolderBox.Text = initialPath;
        Closing += (_, _) => _cts?.Cancel();
    }

    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Select Folder to Analyse", InitialDirectory = Directory.Exists(FolderBox.Text) ? FolderBox.Text : string.Empty };
        if (dlg.ShowDialog(this) == true)
            FolderBox.Text = dlg.FolderName;
    }

    private async void OnScanClick(object sender, RoutedEventArgs e)
    {
        string target = FolderBox.Text.Trim();
        if (!Directory.Exists(target))
        {
            MessageBox.Show(this, "Please select a valid folder.", "Folder Size Analyser", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        ScanBtn.IsEnabled = false;
        CancelBtn.IsEnabled = true;
        ResultsTree.ItemsSource = null;
        StatusText.Text = "Scanning...";

        var progress = new Progress<string>(p => StatusText.Text = $"Scanning: {p}");

        try
        {
            var result = await _service.AnalyzeAsync(target, followSymlinks: false, progress, _cts.Token);
            ResultsTree.ItemsSource = new[] { result.Root };
            string skipped = result.SkippedFolders > 0 ? $" • {result.SkippedFolders} skipped" : string.Empty;
            StatusText.Text = result.WasCancelled
                ? $"Cancelled — partial total: {ByteSizeFormatter.Format(result.Root.SizeBytes)}{skipped}."
                : $"Total: {ByteSizeFormatter.FormatExact(result.Root.SizeBytes)} • {result.Root.FileCount:N0} files in {result.Elapsed.TotalSeconds:F2}s{skipped}.";
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "Scan cancelled.";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Error: {ex.Message}";
        }
        finally
        {
            ScanBtn.IsEnabled = true;
            CancelBtn.IsEnabled = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => _cts?.Cancel();

    private void OnNodeDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ResultsTree.SelectedItem is FolderSizeNode node && node.IsDirectory)
        {
            _onNavigate(node.FullPath);
        }
    }
}
