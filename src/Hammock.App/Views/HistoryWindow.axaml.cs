using Avalonia.Controls;

namespace Hammock.App.Views;

internal sealed partial class HistoryWindow : Window
{
    public HistoryWindow()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
    }
}
