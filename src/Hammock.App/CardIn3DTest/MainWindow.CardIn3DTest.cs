using Avalonia.Controls;
using Avalonia.Threading;
using Hammock.App.CardIn3DTest;

namespace Hammock.App.Views;

public sealed partial class MainWindow
{
    partial void AddCardIn3DTest()
    {
        var item = new MenuItem { Header = TestText.Menu };
        item.Click += (_, _) => new TestWindow().Show(this);
        ((MenuItem)GuideMenu.Parent!).Items.Add(item);

        // For CI, where nobody is there to press the button: measures, writes the numbers to this file and quits.
        if (Environment.GetEnvironmentVariable("HAMMOCK_3D_TEST_REPORT") is { Length: > 0 } file)
        {
            Opened += (_, _) =>
            {
                var window = new TestWindow();
                window.Measured += (_, _) =>
                {
                    File.WriteAllText(file, window.Report);
                    Close();
                };
                window.Show(this);

                // The rate in the window needs a moment of ordinary drawing first.
                DispatcherTimer.RunOnce(window.Measure, TimeSpan.FromSeconds(3));
            };
        }
    }
}
