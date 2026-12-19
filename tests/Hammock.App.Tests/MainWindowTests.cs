using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Hammock.App.Resources;
using Hammock.App.Views;

namespace Hammock.App.Tests;

public sealed class MainWindowTests
{
    [AvaloniaFact]
    public void Opens_with_its_title_and_the_no_project_message_from_resources()
    {
        var window = new MainWindow();
        window.Show();

        Assert.Equal(Strings.AppTitle, window.Title);
        Assert.Equal(Strings.NoProjectHeading, window.FindControl<TextBlock>("EmptyHeading")?.Text);
        window.Close();
    }
}
