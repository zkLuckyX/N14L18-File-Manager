using System.IO;
using System.Windows;
using N14L18.Core.Formatting;
using N14L18.Core.Models;

namespace N14L18.App.Views;

public partial class ConflictDialog : Window
{
    public FileConflictResponse Response { get; private set; } = new(ConflictResolution.Cancel, false);

    public ConflictDialog(FileConflictRequest req)
    {
        InitializeComponent();
        App.ApplyTitleBarTheme(this);

        string name = Path.GetFileName(req.DestinationPath.TrimEnd('\\', '/'));
        HeaderText.Text = req.IsDirectory
            ? $"A folder named \"{name}\" already exists"
            : $"A file named \"{name}\" already exists";
        SubText.Text = req.DestinationPath;

        SourceNameText.Text = Path.GetFileName(req.SourcePath);
        SourceSizeText.Text = req.IsDirectory ? "Folder" : ByteSizeFormatter.FormatExact(req.SourceSize);
        SourceDateText.Text = req.SourceModified.HasValue ? $"Modified: {req.SourceModified:yyyy-MM-dd HH:mm:ss}" : "Modified: unknown";

        DestNameText.Text = name;
        DestSizeText.Text = req.IsDirectory ? "Folder" : ByteSizeFormatter.FormatExact(req.DestinationSize);
        DestDateText.Text = req.DestinationModified.HasValue ? $"Modified: {req.DestinationModified:yyyy-MM-dd HH:mm:ss}" : "Modified: unknown";

        if (!string.IsNullOrEmpty(req.SuggestedKeepBothPath))
        {
            KeepBothBtn.ToolTip = $"Save as {Path.GetFileName(req.SuggestedKeepBothPath)}";
        }
    }

    private void OnReplaceClick(object sender, RoutedEventArgs e)
    {
        Response = new(ConflictResolution.Replace, ApplyAllCheck.IsChecked == true);
        DialogResult = true;
    }

    private void OnSkipClick(object sender, RoutedEventArgs e)
    {
        Response = new(ConflictResolution.Skip, ApplyAllCheck.IsChecked == true);
        DialogResult = true;
    }

    private void OnKeepBothClick(object sender, RoutedEventArgs e)
    {
        Response = new(ConflictResolution.KeepBoth, ApplyAllCheck.IsChecked == true);
        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        Response = new(ConflictResolution.Cancel, false);
        DialogResult = false;
    }
}
