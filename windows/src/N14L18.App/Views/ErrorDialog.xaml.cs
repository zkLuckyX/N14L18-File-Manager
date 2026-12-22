using System.Diagnostics;
using System.IO;
using System.Windows;

namespace N14L18.App.Views;

public partial class ErrorDialog : Window
{
    private readonly string _copyPayload;
    private readonly string? _affectedFolder;

    public ErrorDialog(string title, string message, string? technicalDetails = null, string? affectedFolder = null)
    {
        InitializeComponent();
        App.ApplyTitleBarTheme(this);
        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        _affectedFolder = affectedFolder;

        if (!string.IsNullOrWhiteSpace(technicalDetails))
        {
            DetailsExpander.Visibility = Visibility.Visible;
            DetailsBox.Text = technicalDetails;
            _copyPayload = $"{title}\n{message}\n\nDetails:\n{technicalDetails}";
        }
        else
        {
            _copyPayload = $"{title}\n{message}";
        }

        if (!string.IsNullOrWhiteSpace(affectedFolder) && Directory.Exists(affectedFolder))
        {
            OpenFolderBtn.Visibility = Visibility.Visible;
        }
    }

    private void OnCopyDetailsClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_copyPayload);
            CopyDetailsBtn.Content = "Copied";
        }
        catch { }
    }

    private void OnOpenFolderClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_affectedFolder) || !Directory.Exists(_affectedFolder)) return;
        try
        {
            Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"\"{_affectedFolder}\"", UseShellExecute = true });
        }
        catch { }
    }
}
