using Avalonia;
using Avalonia.Controls;
using Hammock.App.ViewModels;

namespace Hammock.App.Views;

public sealed partial class MainWindow : Window
{
    private bool _closingAfterSave;

    // Room the system's own window buttons take in the top bar: the close, maximise and minimise buttons
    // at the right on Windows and Linux, the three coloured buttons at the left on macOS.
    private const double WindowButtonsRight = 140;
    private const double WindowButtonsLeft = 78;

    public MainWindow()
    {
        InitializeComponent();
        AddCardIn3DTest();

        // Windows reports the change while the XAML is still being loaded, before the top bar exists, so
        // the window only starts listening once everything is built.
        LeaveRoomForWindowButtons(IsExtendedIntoWindowDecorations);
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsExtendedIntoWindowDecorationsProperty)
            {
                LeaveRoomForWindowButtons(IsExtendedIntoWindowDecorations);
            }
        };
    }

    // Only in builds asked for the test of the 3D window (CardIn3DTest/README.md); in every other build this is nothing at all.
    partial void AddCardIn3DTest();

    // When the system can't put the window's content under its title bar, it draws its own title bar above
    // the top bar, and the top bar needs no extra room.
    private void LeaveRoomForWindowButtons(bool extended)
    {
        TopBarContent.Margin = new Thickness(
            16 + (extended && OperatingSystem.IsMacOS() ? WindowButtonsLeft : 0), 0,
            8 + (extended && !OperatingSystem.IsMacOS() ? WindowButtonsRight : 0), 0);
    }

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
