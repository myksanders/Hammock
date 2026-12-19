using Avalonia.Controls;
using Hammock.App.ViewModels;

namespace Hammock.App.Views;

public sealed partial class MainWindow : Window
{
    private bool _closingAfterSave;

    public MainWindow() => InitializeComponent();

    // Closing waits for the last save, so no change is ever lost by quitting.
    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closingAfterSave || DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        e.Cancel = true;
        _closingAfterSave = true;
        await vm.DisposeAsync();
        Close();
    }
}
