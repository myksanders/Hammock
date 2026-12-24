using Hammock.Services.Preferences;
using Hammock.Tests.Shared;

namespace Hammock.Services.Tests.Preferences;

public sealed class PreferencesStoreTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void The_artboard_starts_as_an_outline_in_the_accent_colour()
    {
        var store = new PreferencesStore(_temp.Sub("preferences.json"));

        Assert.Equal(ArtboardStyle.Outline, store.Current.Artboard);
        Assert.Null(store.Current.ArtboardColour);
    }

    [Fact]
    public void Preferences_are_kept_for_next_time()
    {
        var file = _temp.Sub("settings/preferences.json");
        var store = new PreferencesStore(file);
        var changed = 0;
        store.Changed += (_, _) => changed++;

        store.Set(new UserPreferences(ArtboardStyle.Filled, "#ffeedd"));

        Assert.Equal(1, changed);
        Assert.Equal(new UserPreferences(ArtboardStyle.Filled, "#FFEEDD"), new PreferencesStore(file).Current);
    }

    [Fact]
    public void Setting_the_same_preferences_changes_nothing()
    {
        var store = new PreferencesStore(null);
        var changed = 0;
        store.Changed += (_, _) => changed++;

        store.Set(UserPreferences.Default);

        Assert.Equal(0, changed);
    }

    [Theory]
    [InlineData("gold")]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    public void A_colour_that_does_not_read_means_the_accent(string colour)
    {
        var store = new PreferencesStore(null);

        store.Set(new UserPreferences(ArtboardStyle.Outline, colour));

        Assert.Null(store.Current.ArtboardColour);
    }

    [Fact]
    public void A_damaged_file_means_the_defaults()
    {
        var file = _temp.Sub("preferences.json");
        File.WriteAllText(file, "{ not json");

        Assert.Equal(UserPreferences.Default, new PreferencesStore(file).Current);
    }

    [Fact]
    public void Hammock_checks_for_updates_at_start_until_told_not_to()
    {
        var file = _temp.Sub("preferences.json");
        var store = new PreferencesStore(file);
        Assert.True(store.Current.CheckForUpdates);

        store.Set(store.Current with { CheckForUpdates = false });

        Assert.False(new PreferencesStore(file).Current.CheckForUpdates);
    }

    [Fact]
    public void A_file_from_before_updates_still_checks_for_them()
    {
        var file = _temp.Sub("preferences.json");
        File.WriteAllText(file, """{ "artboard": "filled", "artboardColour": "#112233" }""");

        Assert.Equal(new UserPreferences(ArtboardStyle.Filled, "#112233", CheckForUpdates: true), new PreferencesStore(file).Current);
    }

    [Fact]
    public void A_relative_path_is_refused() =>
        Assert.Throws<ArgumentException>(() => new PreferencesStore(Path.Combine("Hammock", "preferences.json")));

    [Fact]
    public void Words_that_arent_keywords_are_kept_for_next_time()
    {
        var file = _temp.Sub("preferences.json");
        new PreferencesStore(file).Set(UserPreferences.Default with { NotKeywords = ["Unit", "Main phase"], ShowWirePictures = false });

        var current = new PreferencesStore(file).Current;
        Assert.Equal(["Unit", "Main phase"], current.NotKeywords);
        Assert.False(current.ShowWirePictures);
    }
}
