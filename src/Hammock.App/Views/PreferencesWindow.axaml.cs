using Avalonia.Controls;
using Avalonia.Input;
using Hammock.App.ViewModels;

namespace Hammock.App.Views;

internal sealed partial class PreferencesWindow : Window
{
    public PreferencesWindow()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();

        // The typed colour applies when the box is left or on Enter, like the design panels.
        CustomColourBox.LostFocus += (_, _) => (DataContext as PreferencesViewModel)?.CommitCustomColour();
        CustomColourBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && DataContext is PreferencesViewModel model)
            {
                model.CommitCustomColour();
                e.Handled = true;
            }
        };
    }
}
