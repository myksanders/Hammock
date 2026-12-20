using Avalonia.Controls;

namespace Hammock.App.Views;

/// <summary>The Export set as PNG window.</summary>
internal sealed partial class ExportWindow : Window
{
    public ExportWindow()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
    }
}
