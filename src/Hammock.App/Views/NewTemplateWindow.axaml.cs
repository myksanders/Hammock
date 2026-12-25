using Avalonia.Controls;

namespace Hammock.App.Views;

/// <summary>The New template window.</summary>
internal sealed partial class NewTemplateWindow : Window
{
    public NewTemplateWindow()
    {
        InitializeComponent();
        CreateButton.Click += (_, _) => Close(true);
        CancelButton.Click += (_, _) => Close(false);
        Opened += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }
}
