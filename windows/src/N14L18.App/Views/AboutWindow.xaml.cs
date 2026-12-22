using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using N14L18.Core;
using N14L18.Core.Interfaces;

namespace N14L18.App.Views;

public partial class AboutWindow : Window
{
    private readonly ILoggingService _log;
    private readonly IPlatformService _platform;

    public AboutWindow(ILoggingService log, IPlatformService platform)
    {
        InitializeComponent();
        App.ApplyTitleBarTheme(this);
        _log = log;
        _platform = platform;

        AppNameText.Text = AppConstants.AppName;
        VersionText.Text = $"File Manager • Version {AppConstants.AppVersion}";
        RuntimeInfoText.Text =
            $"Runtime: {RuntimeInformation.FrameworkDescription}\n" +
            $"OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})\n" +
            $"Settings & Data: {AppConstants.GetAppDataDirectory()}";
    }

    private void OnOpenLogFolderClick(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_log.LogsDirectory);
        _platform.ShowInExplorer(_log.LogsDirectory);
    }
}
