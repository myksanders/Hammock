using Avalonia.Controls;

namespace Hammock.App.Views;

/// <summary>The Print Setup window: settings beside a preview of the sheets, and Export PDF (decision Z).</summary>
internal sealed partial class PrintSetupWindow : Window
{
    public PrintSetupWindow()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
    }
}
