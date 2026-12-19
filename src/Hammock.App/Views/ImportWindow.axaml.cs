using Avalonia.Controls;

namespace Hammock.App.Views;

internal sealed partial class ImportWindow : Window
{
    public ImportWindow()
    {
        InitializeComponent();
        ImportButton.Click += (_, _) => Close(true);
        CancelButton.Click += (_, _) => Close(false);
    }
}
