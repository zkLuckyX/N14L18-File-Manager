using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using N14L18.App.Services;
using N14L18.App.Views;
using N14L18.Core;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;
using N14L18.Core.ViewModels;
using N14L18.Services;
using N14L18.Windows;

namespace N14L18.App;

public partial class App : Application
{
    private LoggingService? _logger;
    private SettingsService? _settingsService;
    private WindowsPlatformService? _platformService;
    private MainViewModel? _mainViewModel;
    private bool _currentIsDark = true;

    public bool IsDarkThemeActive => _currentIsDark;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _settingsService = new SettingsService();
        var initialSettings = _settingsService.Load();

        _logger = new LoggingService(isEnabled: () => _settingsService.Current.EnableFileLogging);
        _logger.Info($"{AppConstants.AppName} {AppConstants.AppVersion} starting.");

        // Global exception guards so unexpected runtime issues are logged cleanly without crashing silently
        DispatcherUnhandledException += (_, args) =>
        {
            _logger.Error("Unhandled UI exception.", args.Exception);
            args.Handled = true;
            try
            {
                var err = new ErrorDialog("Unexpected Error", "An unexpected error occurred in N14L18. Details have been written to the local log.", args.Exception.ToString(), _logger.LogsDirectory);
                err.ShowDialog();
            }
            catch { }
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                _logger.Error("Unhandled domain exception.", ex);
        };

        _platformService = new WindowsPlatformService();
        _platformService.StartWatchers();
        _platformService.SystemThemeChanged += (_, _) =>
        {
            if (_settingsService.Current.ThemeMode == AppThemeMode.System)
                Dispatcher.Invoke(() => ApplyTheme(_settingsService.Current));
        };

        _settingsService.SettingsChanged += (_, updated) =>
        {
            Dispatcher.Invoke(() => ApplyTheme(updated));
        };

        ApplyTheme(initialSettings);

        var fileSystem = new FileSystemService(_logger);
        var fileOps = new FileOperationService(_logger);
        var searchService = new SearchService(_logger);
        var bookmarks = new BookmarkService(log: _logger);
        var recent = new RecentLocationsService(log: _logger);
        var savedSearches = new SavedSearchService(log: _logger);
        var archiveService = new ArchiveService(_logger);
        var undoService = new UndoService(_logger);
        var previewService = new PreviewService();
        var duplicateService = new DuplicateFinderService();
        var folderSizeService = new FolderSizeService();
        var batchRenameService = new BatchRenameService();
        var thumbnailService = new WindowsThumbnailService();
        var clipboardService = new WindowsClipboardService();
        var dispatcherService = new WpfDispatcherService(Dispatcher);

        var dialogService = new WpfDialogService(
            _settingsService,
            fileSystem,
            fileOps,
            folderSizeService,
            batchRenameService,
            duplicateService,
            undoService,
            thumbnailService,
            _platformService,
            _logger,
            () => MainWindow);

        _mainViewModel = new MainViewModel(
            fileSystem,
            fileOps,
            searchService,
            _settingsService,
            bookmarks,
            recent,
            savedSearches,
            archiveService,
            undoService,
            previewService,
            thumbnailService,
            _platformService,
            clipboardService,
            dialogService,
            dispatcherService,
            _logger);

        var mainWindow = new MainWindow(_mainViewModel, _settingsService, _platformService, clipboardService, this);
        MainWindow = mainWindow;
        mainWindow.Show();

        string? startArg = e.Args.Length > 0 ? e.Args[0] : null;
        await _mainViewModel.InitializeAsync(startArg);
    }

    public void ApplyTheme(AppSettings settings)
    {
        bool useDark = settings.ThemeMode switch
        {
            AppThemeMode.Dark => true,
            AppThemeMode.Light => false,
            _ => _platformService?.IsSystemDarkTheme() ?? false
        };

        _currentIsDark = useDark;
        string themeUri = useDark ? "Themes/DarkTheme.xaml" : "Themes/LightTheme.xaml";

        var merged = Resources.MergedDictionaries;
        if (merged.Count > 0)
        {
            merged[0] = new ResourceDictionary { Source = new Uri(themeUri, UriKind.Relative) };
        }

        // Apply selected accent preset dynamically
        var preset = AppConstants.AccentPresets.FirstOrDefault(p =>
            string.Equals(p.Name, settings.AccentName, StringComparison.OrdinalIgnoreCase))
            ?? AppConstants.AccentPresets[0];

        var primaryColor = (Color)ColorConverter.ConvertFromString(useDark ? preset.PrimaryHex : preset.DarkHex);
        var hoverColor = (Color)ColorConverter.ConvertFromString(useDark ? preset.LightHex : preset.PrimaryHex);
        var pressedColor = (Color)ColorConverter.ConvertFromString(preset.DarkHex);

        Resources["AccentBrush"] = new SolidColorBrush(primaryColor);
        Resources["AccentHoverBrush"] = new SolidColorBrush(hoverColor);
        Resources["AccentPressedBrush"] = new SolidColorBrush(pressedColor);

        // Apply dark/light title bar via DWM to all open windows
        foreach (Window win in Windows)
        {
            var hwnd = new WindowInteropHelper(win).Handle;
            if (hwnd != IntPtr.Zero)
                WindowsPlatformService.ApplyDarkTitleBar(hwnd, useDark);
        }
    }

    public static void ApplyTitleBarTheme(Window window)
    {
        if (Current is App app)
        {
            window.SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                WindowsPlatformService.ApplyDarkTitleBar(hwnd, app.IsDarkThemeActive);
            };
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _platformService?.StopWatchers();
        _mainViewModel?.Dispose();
        _logger?.Info($"{AppConstants.AppName} exiting.");
        base.OnExit(e);
    }
}
