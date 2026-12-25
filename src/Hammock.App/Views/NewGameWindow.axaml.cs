using Avalonia.Controls;
using Avalonia.Threading;
using Hammock.App.ViewModels;

namespace Hammock.App.Views;

/// <summary>The New project window (ADR 0057).</summary>
internal sealed partial class NewGameWindow : Window
{
    public NewGameWindow()
    {
        InitializeComponent();
        CreateButton.Click += (_, _) => Close(true);
        CancelButton.Click += (_, _) => Close(false);
        NextButton.Click += (_, _) => FocusName();
        ExampleButton.Click += (_, _) => FocusName();
        EmptyButton.Click += (_, _) => FocusName();
    }

    // On the last page the suggested name is ready to type over.
    private void FocusName() => Dispatcher.UIThread.Post(() =>
    {
        if (DataContext is NewGameViewModel { IsPlace: true })
        {
            NameBox.Focus();
            NameBox.SelectAll();
        }
    });
}
