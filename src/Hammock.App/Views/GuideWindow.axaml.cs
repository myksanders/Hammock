using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Hammock.App.ViewModels;
using Hammock.Services.Help;

namespace Hammock.App.Views;

/// <summary>The user guide, built into the app from docs/guide.</summary>
public sealed partial class GuideWindow : Window
{
    private GuidePage? _shown;

    public GuideWindow()
    {
        InitializeComponent();
        PageView.OpenPicture = Open;
        PageView.Followed += (_, link) => Model?.Go(link);
        DataContextChanged += (_, _) =>
        {
            if (Model is { } model)
            {
                model.Went += (_, _) => ShowPlace(model);
                ShowPlace(model);
            }
        };

        // The page's width, and so where its headings are, is only known once the window is up.
        Opened += (_, _) => ScrollTo(Model?.Place.Anchor);

        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.F && (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta)))
            {
                SearchBox.Focus();
                SearchBox.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                // Esc clears a search first, then closes.
                if (Model is { HasQuery: true } model)
                {
                    model.Query = "";
                }
                else
                {
                    Close();
                }

                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
    }

    private GuideViewModel? Model => DataContext as GuideViewModel;

    internal static Guide LoadGuide() => Guide.Load(file =>
    {
        using var reader = new StreamReader(Open(file));
        return reader.ReadToEnd();
    });

    private static Stream Open(string file) => AssetLoader.Open(new Uri("avares://Hammock/Guide/" + file));

    private void ShowPlace(GuideViewModel model)
    {
        if (_shown != model.Page)
        {
            _shown = model.Page;
            PageView.Show(model.Page);
        }

        ScrollTo(model.Place.Anchor);
    }

    private void ScrollTo(string? anchor)
    {
        UpdateLayout();
        Scroller.Offset = new Vector(0, PageView.OffsetOf(anchor));
    }
}
