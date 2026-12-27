using Avalonia.Controls;

namespace Hammock.App.Views;

/// <summary>The Export for 3D window.</summary>
internal sealed partial class Export3DWindow : Window
{
    public Export3DWindow()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
    }
}
