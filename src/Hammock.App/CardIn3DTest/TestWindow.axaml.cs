using Avalonia.Controls;
using Avalonia.Input.Platform;
using Hammock.App.ViewModels;

namespace Hammock.App.CardIn3DTest;

/// <summary>A test, not a feature: how quickly this computer draws a card in 3D (README.md in this folder).</summary>
internal sealed partial class TestWindow : Window
{
    public TestWindow()
    {
        InitializeComponent();
        if (View.Error is { } error)
        {
            DrawnBy.Text = Wording.Format(TestText.Failed, error);
            MeasureButton.IsEnabled = false;
            return;
        }

        View.Drawn += (_, news) => Show(news);
        FoilSlider.ValueChanged += (_, e) => View.Foil = e.NewValue;
        SwayBox.IsCheckedChanged += (_, _) => View.Sways = SwayBox.IsChecked == true;
        MeasureButton.Click += (_, _) => Measure();
        CopyButton.Click += async (_, _) =>
        {
            if (Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(Report);
                Status.Text = TestText.Copied;
            }
        };
    }

    /// <summary>The numbers, once measured.</summary>
    public string? Report { get; private set; }

    public event EventHandler? Measured;

    public void Measure()
    {
        MeasureButton.IsEnabled = CopyButton.IsEnabled = false;
        View.Measure();
    }

    private void Show(FrameNews news)
    {
        DrawnBy.Text = news.OnGraphicsCard ? TestText.OnCard : TestText.OnProcessor;
        FrameText.Text = Wording.Format(TestText.Frame, news.Milliseconds, news.FramesPerSecond, news.Pixels.Width, news.Pixels.Height);
        if (news.Report is { } report)
        {
            Report = report;
            ReportText.Text = report;
            ReportText.IsVisible = MeasureButton.IsEnabled = CopyButton.IsEnabled = true;
            Status.Text = TestText.Done;
            Measured?.Invoke(this, EventArgs.Empty);
        }
        else if (news.Measuring is { } size)
        {
            Status.Text = Wording.Format(TestText.Measuring, size);
        }
    }
}
