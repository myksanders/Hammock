using Avalonia.Controls;

namespace Hammock.App.Views;

/// <summary>The Card size window.</summary>
internal sealed partial class CardSizeWindow : Window
{
    public CardSizeWindow()
    {
        InitializeComponent();
        ChangeButton.Click += (_, _) => Close(true);
        CancelButton.Click += (_, _) => Close(false);
    }
}
