using Avalonia.Controls;

namespace Hammock.App.Views;

internal sealed partial class FieldsWindow : Window
{
    public FieldsWindow()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
    }
}
