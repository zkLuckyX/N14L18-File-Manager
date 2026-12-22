using System.Windows;

namespace N14L18.App.Views;

public partial class HelpWindow : Window
{
    public HelpWindow()
    {
        InitializeComponent();
        App.ApplyTitleBarTheme(this);
    }
}
