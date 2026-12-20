using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Hammock.App.Controls;

namespace Hammock.App.Tests;

/// <summary>The look (ADR 0016): the palette, fonts and icons load, and their licences ship with the app.</summary>
public sealed partial class ThemeTests
{
    [GeneratedRegex("""x:Key="(Icon\.[A-Za-z]+)">""")]
    private static partial Regex IconKey();

    [GeneratedRegex("""StaticResource (Icon\.[A-Za-z]+)\}""")]
    private static partial Regex IconUse();

    private static string AppSource => Path.Combine(Hammock.Tests.Shared.Repo.Root, "src", "Hammock.App");

    private static object Resource(string key) =>
        Application.Current!.TryGetResource(key, Application.Current.ActualThemeVariant, out var value)
            ? value!
            : throw new KeyNotFoundException(key);

    [AvaloniaFact]
    public void Every_icon_is_a_geometry_in_the_24_unit_grid()
    {
        var keys = IconKey().Matches(File.ReadAllText(Path.Combine(AppSource, "Theme", "Icons.axaml"))).Select(m => m.Groups[1].Value).ToList();

        Assert.NotEmpty(keys);
        Assert.All(keys, key =>
        {
            var bounds = Assert.IsAssignableFrom<Geometry>(Resource(key)).Bounds;
            Assert.True(bounds.Width > 0 || bounds.Height > 0, key);
            Assert.True(bounds.X >= 0 && bounds.Y >= 0 && bounds.Right <= 24 && bounds.Bottom <= 24, $"{key}: {bounds}");
        });
    }

    [Fact]
    public void Every_icon_the_views_use_exists()
    {
        var keys = IconKey().Matches(File.ReadAllText(Path.Combine(AppSource, "Theme", "Icons.axaml"))).Select(m => m.Groups[1].Value).ToHashSet();
        var used = Directory.GetFiles(Path.Combine(AppSource, "Views"), "*.axaml")
            .SelectMany(file => IconUse().Matches(File.ReadAllText(file)).Select(m => m.Groups[1].Value))
            .ToHashSet();

        Assert.NotEmpty(used);
        Assert.Empty(used.Except(keys));
    }

    [GeneratedRegex("#[0-9A-Fa-f]{3,8}\\b|Brushes\\.[A-Z]")]
    private static partial Regex ColourValue();

    [Fact]
    public void Views_take_their_colours_from_the_palette()
    {
        var offenders = Directory.GetFiles(Path.Combine(AppSource, "Views"))
            .SelectMany(file => ColourValue().Matches(File.ReadAllText(file)).Select(m => $"{Path.GetFileName(file)}: {m.Value}"))
            .ToList();

        Assert.Empty(offenders);
    }

    [AvaloniaTheory]
    [InlineData("Hammock.BodyFont", FontWeight.Normal, "IBM Plex Mono")]
    [InlineData("Hammock.BodyFont", FontWeight.SemiBold, "IBM Plex Mono SemiBold")]
    [InlineData("Hammock.DisplayFont", FontWeight.SemiBold, "Chakra Petch SemiBold")]
    [InlineData("Hammock.DisplayFont", FontWeight.Bold, "Chakra Petch")]
    public void The_theme_fonts_are_built_into_the_app(string key, FontWeight weight, string face)
    {
        var font = Assert.IsType<FontFamily>(Resource(key));

        Assert.True(FontManager.Current.TryGetGlyphTypeface(new Typeface(font, weight: weight), out var glyphs));
        Assert.Equal(face, glyphs.FamilyName);
    }

    [AvaloniaFact]
    public void The_standard_controls_use_the_theme_font_and_accent()
    {
        Assert.Same(Resource("Hammock.BodyFont"), Resource("ContentControlThemeFontFamily"));
        Assert.Equal(Resource("Hammock.AccentColor"), Resource("SystemAccentColor"));
    }

    [Theory]
    [InlineData("ibm-plex-mono.txt")]
    [InlineData("chakra-petch.txt")]
    [InlineData("tabler-icons.txt")]
    public void The_font_and_icon_licences_ship_next_to_the_app(string file) =>
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "licenses", file)));

    [Fact]
    public void Titles_are_capitalised_for_the_current_language()
    {
        Assert.Equal("SETS", Caps.Converter.Convert("Sets", typeof(string), null, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Null(Caps.Converter.Convert(null, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture));
    }

    [AvaloniaFact]
    public void A_panel_outline_cuts_two_corners_and_stays_inside_its_bounds()
    {
        var outline = ChamferBorder.Outline(new Size(200, 100), chamfer: 10, stroke: 1);

        Assert.Equal(new Rect(0.5, 0.5, 199, 99), outline.Bounds);
        Assert.False(outline.FillContains(new Point(199, 1)));  // top-right cut
        Assert.False(outline.FillContains(new Point(1, 99)));   // bottom-left cut
        Assert.True(outline.FillContains(new Point(1, 1)));     // top-left kept
        Assert.True(outline.FillContains(new Point(199, 99)));  // bottom-right kept
    }

    [AvaloniaFact]
    public void A_cut_never_reaches_past_the_middle_of_a_small_panel()
    {
        var outline = ChamferBorder.Outline(new Size(20, 8), chamfer: 10, stroke: 0);

        Assert.Equal(new Rect(0, 0, 20, 8), outline.Bounds);
        Assert.True(outline.FillContains(new Point(1, 1)));     // the cuts meet no further than the middle
        Assert.True(outline.FillContains(new Point(19, 7)));
        Assert.False(outline.FillContains(new Point(19.5, 0.5)));
    }

    [AvaloniaFact]
    public void An_icon_draws_in_the_colour_of_the_text_around_it()
    {
        var icon = new Icon { Data = (Geometry)Resource("Icon.Add") };
        var button = new Button { Foreground = Brushes.Orange, Content = icon };
        var window = new Window { Content = button };
        window.Show();

        Assert.Same(Brushes.Orange, icon.Foreground);
        window.Close();
    }
}
