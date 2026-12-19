using Avalonia.Controls;

namespace Hammock.App.Views;

internal sealed partial class FieldsWindow : Window
{
    public FieldsWindow()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
    }

    /// <summary>Dialogs opened from this window appear over it.</summary>
    public Dialogs? Dialogs { get; init; }
}
