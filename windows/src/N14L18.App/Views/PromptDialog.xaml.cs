using System.Windows;

namespace N14L18.App.Views;

public partial class PromptDialog : Window
{
    public string ResponseText => InputBox.Text;

    public PromptDialog(string title, string message, string initialValue = "")
    {
        InitializeComponent();
        App.ApplyTitleBarTheme(this);
        Title = title;
        MessageText.Text = message;
        InputBox.Text = initialValue;
        Loaded += (_, _) =>
        {
            InputBox.Focus();
            // Select stem before extension if editing a filename
            int dot = initialValue.LastIndexOf('.');
            if (dot > 0 && title.Contains("File", StringComparison.OrdinalIgnoreCase))
                InputBox.Select(0, dot);
            else
                InputBox.SelectAll();
        };
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }
}
