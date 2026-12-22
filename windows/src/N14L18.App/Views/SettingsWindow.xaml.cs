using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using N14L18.Core;
using N14L18.Core.Formatting;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;

namespace N14L18.App.Views;

public partial class SettingsWindow : Window
{
    private readonly ISettingsService _settingsService;
    private readonly IThumbnailService _thumbnailService;
    private readonly ILoggingService _log;
    private readonly IPlatformService _platform;
    private AppSettings _draft;

    public SettingsWindow(ISettingsService settingsService, IThumbnailService thumbnailService, ILoggingService log, IPlatformService platform)
    {
        InitializeComponent();
        App.ApplyTitleBarTheme(this);
        _settingsService = settingsService;
        _thumbnailService = thumbnailService;
        _log = log;
        _platform = platform;
        _draft = settingsService.Current.Clone();

        ThemeCombo.ItemsSource = Enum.GetValues<AppThemeMode>();
        AccentCombo.ItemsSource = AppConstants.AccentPresets.Select(p => p.Name).ToList();
        StartLocationCombo.ItemsSource = Enum.GetValues<StartLocationMode>();
        DefaultViewCombo.ItemsSource = Enum.GetValues<ViewMode>();

        BindFromDraft();
        UpdateCacheSizeText();
    }

    private void BindFromDraft()
    {
        ThemeCombo.SelectedItem = _draft.ThemeMode;
        AccentCombo.SelectedItem = _draft.AccentName;
        StartLocationCombo.SelectedItem = _draft.StartLocationMode;
        CustomStartFolderBox.Text = _draft.CustomStartFolder;
        CustomFolderPanel.Visibility = _draft.StartLocationMode == StartLocationMode.CustomFolder ? Visibility.Visible : Visibility.Collapsed;
        RestoreTabsCheck.IsChecked = _draft.RestoreLastTabs;
        TrackRecentCheck.IsChecked = _draft.TrackRecentLocations;
        DefaultViewCombo.SelectedItem = _draft.DefaultViewMode;
        FoldersFirstCheck.IsChecked = _draft.FoldersFirst;
        ShowExtensionsCheck.IsChecked = _draft.ShowFileExtensions;
        ShowHiddenCheck.IsChecked = _draft.ShowHiddenFiles;
        ShowSystemCheck.IsChecked = _draft.ShowSystemFiles;
        ConfirmPermanentCheck.IsChecked = _draft.ConfirmBeforePermanentDelete;
        ConfirmRecycleCheck.IsChecked = _draft.ConfirmBeforeRecycleDelete;
        SearchIncludeHiddenCheck.IsChecked = _draft.SearchIncludeHiddenByDefault;
        MaxContentSearchMbBox.Text = Math.Max(1, _draft.MaxContentSearchSizeBytes / (1024 * 1024)).ToString();
        EnableThumbnailsCheck.IsChecked = _draft.EnableThumbnails;
        EnableLoggingCheck.IsChecked = _draft.EnableFileLogging;
        FollowSymlinksCheck.IsChecked = _draft.FollowSymlinksInRecursiveOps;
    }

    private void UpdateCacheSizeText()
    {
        long bytes = _thumbnailService.GetCacheSizeBytes();
        ThumbCacheSizeText.Text = $"Cache size: {ByteSizeFormatter.Format(bytes)}";
    }

    private void OnStartLocationSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        CustomFolderPanel.Visibility = StartLocationCombo.SelectedItem is StartLocationMode.CustomFolder
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void OnBrowseCustomFolderClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Select Default Start Folder" };
        if (dlg.ShowDialog(this) == true)
            CustomStartFolderBox.Text = dlg.FolderName;
    }

    private void OnClearThumbCacheClick(object sender, RoutedEventArgs e)
    {
        _thumbnailService.ClearCache();
        UpdateCacheSizeText();
    }

    private void OnOpenLogsClick(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_log.LogsDirectory);
        _platform.ShowInExplorer(_log.LogsDirectory);
    }

    private void OnClearLogsClick(object sender, RoutedEventArgs e)
    {
        _log.ClearLogs();
        MessageBox.Show(this, "Application logs cleared.", AppConstants.AppName, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OnResetDefaultsClick(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Reset all N14L18 settings to their default values?", "Reset Settings", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        _draft = _settingsService.ResetToDefaults();
        BindFromDraft();
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (ThemeCombo.SelectedItem is AppThemeMode tm) _draft.ThemeMode = tm;
        if (AccentCombo.SelectedItem is string accent) _draft.AccentName = accent;
        if (StartLocationCombo.SelectedItem is StartLocationMode slm) _draft.StartLocationMode = slm;
        _draft.CustomStartFolder = CustomStartFolderBox.Text.Trim();
        _draft.RestoreLastTabs = RestoreTabsCheck.IsChecked == true;
        _draft.TrackRecentLocations = TrackRecentCheck.IsChecked == true;
        if (DefaultViewCombo.SelectedItem is ViewMode vm) _draft.DefaultViewMode = vm;
        _draft.FoldersFirst = FoldersFirstCheck.IsChecked == true;
        _draft.ShowFileExtensions = ShowExtensionsCheck.IsChecked == true;
        _draft.ShowHiddenFiles = ShowHiddenCheck.IsChecked == true;
        _draft.ShowSystemFiles = ShowSystemCheck.IsChecked == true;
        _draft.ConfirmBeforePermanentDelete = ConfirmPermanentCheck.IsChecked == true;
        _draft.ConfirmBeforeRecycleDelete = ConfirmRecycleCheck.IsChecked == true;
        _draft.SearchIncludeHiddenByDefault = SearchIncludeHiddenCheck.IsChecked == true;
        if (long.TryParse(MaxContentSearchMbBox.Text, out long mb) && mb >= 1 && mb <= 100)
            _draft.MaxContentSearchSizeBytes = mb * 1024 * 1024;
        _draft.EnableThumbnails = EnableThumbnailsCheck.IsChecked == true;
        _draft.EnableFileLogging = EnableLoggingCheck.IsChecked == true;
        _draft.FollowSymlinksInRecursiveOps = FollowSymlinksCheck.IsChecked == true;

        _settingsService.Save(_draft);
        DialogResult = true;
    }
}
