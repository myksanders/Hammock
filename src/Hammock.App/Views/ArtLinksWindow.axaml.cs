using Avalonia.Controls;
using Avalonia.Input;
using Hammock.App.ViewModels;

namespace Hammock.App.Views;

/// <summary>The Card art window. The pattern applies when its box is left or on Enter, as the designer's boxes do.</summary>
internal sealed partial class ArtLinksWindow : Window
{
    public ArtLinksWindow()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
        PatternBox.LostFocus += (_, _) => Model?.CommitPattern();
        PatternBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Model is { } m)
            {
                m.CommitPattern();
                e.Handled = true;
            }
        };
    }

    private ArtLinksViewModel? Model => DataContext as ArtLinksViewModel;
}
