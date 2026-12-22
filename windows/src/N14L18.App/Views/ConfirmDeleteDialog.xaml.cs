using System.IO;
using System.Windows;
using System.Windows.Media;

namespace N14L18.App.Views;

public partial class ConfirmDeleteDialog : Window
{
    public ConfirmDeleteDialog(IReadOnlyList<string> paths, bool isPermanent)
    {
        InitializeComponent();
        App.ApplyTitleBarTheme(this);

        int count = paths.Count;
        if (isPermanent)
        {
            Title = "Permanently Delete — N14L18";
            HeaderText.Text = count == 1 ? "Permanently delete this item?" : $"Permanently delete {count} items?";
            SubText.Text = "This bypasses the Windows Recycle Bin and CANNOT be undone. Check the items carefully before continuing.";
            WarnIcon.Fill = (Brush)FindResource("DangerBrush");
            ConfirmBtn.Content = "Delete Permanently";
            ConfirmBtn.Style = (Style)FindResource("DangerButton");
        }
        else
        {
            Title = "Move to Recycle Bin — N14L18";
            HeaderText.Text = count == 1 ? "Move this item to the Recycle Bin?" : $"Move {count} items to the Recycle Bin?";
            SubText.Text = "You can restore these items later from the Windows Recycle Bin.";
            WarnIcon.Fill = (Brush)FindResource("WarningBrush");
            ConfirmBtn.Content = "Move to Recycle Bin";
            ConfirmBtn.Style = (Style)FindResource("PrimaryButton");
        }

        var lines = paths.Take(12).Select(p => $"• {Path.GetFileName(p.TrimEnd('\\', '/'))}  ({p})").ToList();
        if (paths.Count > 12) lines.Add($"...and {paths.Count - 12} more item(s).");
        ItemListText.Text = string.Join(Environment.NewLine, lines);
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
