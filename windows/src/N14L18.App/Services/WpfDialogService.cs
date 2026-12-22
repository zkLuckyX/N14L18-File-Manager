using System.Windows;
using Microsoft.Win32;
using N14L18.App.Views;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;

namespace N14L18.App.Services;

public sealed class WpfDialogService : IDialogService
{
    private readonly ISettingsService _settings;
    private readonly IFileSystemService _fileSystem;
    private readonly IFileOperationService _fileOps;
    private readonly IFolderSizeService _folderSize;
    private readonly IBatchRenameService _batchRename;
    private readonly IDuplicateFinderService _duplicateFinder;
    private readonly IUndoService _undoService;
    private readonly IThumbnailService _thumbnailService;
    private readonly IPlatformService _platform;
    private readonly ILoggingService _log;
    private readonly Func<Window?> _getOwner;

    public WpfDialogService(
        ISettingsService settings,
        IFileSystemService fileSystem,
        IFileOperationService fileOps,
        IFolderSizeService folderSize,
        IBatchRenameService batchRename,
        IDuplicateFinderService duplicateFinder,
        IUndoService undoService,
        IThumbnailService thumbnailService,
        IPlatformService platform,
        ILoggingService log,
        Func<Window?> getOwner)
    {
        _settings = settings;
        _fileSystem = fileSystem;
        _fileOps = fileOps;
        _folderSize = folderSize;
        _batchRename = batchRename;
        _duplicateFinder = duplicateFinder;
        _undoService = undoService;
        _thumbnailService = thumbnailService;
        _platform = platform;
        _log = log;
        _getOwner = getOwner;
    }

    public Task<FileConflictResponse> ShowConflictDialogAsync(FileConflictRequest request)
    {
        var tcs = new TaskCompletionSource<FileConflictResponse>();
        Application.Current.Dispatcher.Invoke(() =>
        {
            var dlg = new ConflictDialog(request) { Owner = _getOwner() };
            dlg.ShowDialog();
            tcs.SetResult(dlg.Response);
        });
        return tcs.Task;
    }

    public bool ConfirmRecycleDelete(IReadOnlyList<string> paths)
    {
        bool result = false;
        Application.Current.Dispatcher.Invoke(() =>
        {
            var dlg = new ConfirmDeleteDialog(paths, isPermanent: false) { Owner = _getOwner() };
            result = dlg.ShowDialog() == true;
        });
        return result;
    }

    public bool ConfirmPermanentDelete(IReadOnlyList<string> paths)
    {
        bool result = false;
        Application.Current.Dispatcher.Invoke(() =>
        {
            var dlg = new ConfirmDeleteDialog(paths, isPermanent: true) { Owner = _getOwner() };
            result = dlg.ShowDialog() == true;
        });
        return result;
    }

    public string? PromptText(string title, string message, string initialValue = "")
    {
        string? result = null;
        Application.Current.Dispatcher.Invoke(() =>
        {
            var dlg = new PromptDialog(title, message, initialValue) { Owner = _getOwner() };
            if (dlg.ShowDialog() == true)
                result = dlg.ResponseText;
        });
        return result;
    }

    public string? PickFolder(string title, string? initialPath = null)
    {
        var dlg = new OpenFolderDialog
        {
            Title = title,
            Multiselect = false
        };
        if (!string.IsNullOrWhiteSpace(initialPath) && System.IO.Directory.Exists(initialPath))
            dlg.InitialDirectory = initialPath;

        return dlg.ShowDialog(_getOwner()) == true ? dlg.FolderName : null;
    }

    public string? PickSaveZipFile(string suggestedName, string? initialDirectory = null)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Create ZIP Archive",
            FileName = suggestedName,
            DefaultExt = ".zip",
            Filter = "ZIP Archive (*.zip)|*.zip"
        };
        if (!string.IsNullOrWhiteSpace(initialDirectory) && System.IO.Directory.Exists(initialDirectory))
            dlg.InitialDirectory = initialDirectory;

        return dlg.ShowDialog(_getOwner()) == true ? dlg.FileName : null;
    }

    public void ShowInfo(string title, string message)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            MessageBox.Show(_getOwner(), message, title, MessageBoxButton.OK, MessageBoxImage.Information);
        });
    }

    public void ShowError(string title, string message, string? technicalDetails = null, string? affectedFolder = null)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            var dlg = new ErrorDialog(title, message, technicalDetails, affectedFolder) { Owner = _getOwner() };
            dlg.ShowDialog();
        });
    }

    public void ShowProperties(string path)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            var win = new PropertiesWindow(path, _fileSystem, _folderSize, _platform) { Owner = _getOwner() };
            win.Show();
        });
    }

    public void ShowSettings()
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            var win = new SettingsWindow(_settings, _thumbnailService, _log, _platform) { Owner = _getOwner() };
            win.ShowDialog();
        });
    }

    public void ShowAbout()
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            var win = new AboutWindow(_log, _platform) { Owner = _getOwner() };
            win.ShowDialog();
        });
    }

    public void ShowHelp()
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            var win = new HelpWindow { Owner = _getOwner() };
            win.Show();
        });
    }

    public void ShowBatchRename(IReadOnlyList<FileItem> items, Action onApplied)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            var win = new BatchRenameWindow(items, _batchRename, _undoService, onApplied) { Owner = _getOwner() };
            win.ShowDialog();
        });
    }

    public void ShowDuplicateFinder(string initialPath, Action onChanged)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            var win = new DuplicateFinderWindow(initialPath, _duplicateFinder, _fileOps, _platform, _settings, onChanged) { Owner = _getOwner() };
            win.Show();
        });
    }

    public void ShowFolderSizeAnalyzer(string initialPath, Action<string> onNavigate)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            var win = new FolderSizeWindow(initialPath, _folderSize, onNavigate) { Owner = _getOwner() };
            win.Show();
        });
    }
}
