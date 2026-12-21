using Avalonia.Controls;
using Avalonia.Threading;

namespace Hammock.App.Views;

/// <summary>Find and Replace (<see cref="ViewModels.FindReplaceViewModel"/>), opened from the Edit menu or with Ctrl+H.</summary>
internal sealed partial class FindReplaceWindow : Window
{
    public FindReplaceWindow()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
        Opened += (_, _) => Dispatcher.UIThread.Post(() => FindBox.Focus(), DispatcherPriority.Input);
    }
}
