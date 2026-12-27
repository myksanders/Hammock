using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hammock.Model;

namespace Hammock.Services.Preferences;

/// <summary>How the design canvas shows the card's sheet (its artboard, out to the bleed).</summary>
public enum ArtboardStyle
{
    /// <summary>Only an outline: the layers sit on the dark canvas, so the sheet doesn't glare.</summary>
    Outline,

    /// <summary>A filled sheet, like paper.</summary>
    Filled,
}

/// <summary>Which way a number box is dragged to change its number.</summary>
public enum NumberDrag
{
    /// <summary>Up raises the number, down lowers it.</summary>
    UpDown,

    /// <summary>Right raises the number, left lowers it.</summary>
    LeftRight,
}

/// <summary>Which way a card tips in the 3D window when it is dragged up or down.</summary>
public enum TiltDrag
{
    /// <summary>The side that shows goes with the pointer: dragged down, it faces down.</summary>
    WithPointer,

    /// <summary>Dragged down, it faces up.</summary>
    AgainstPointer,
}

/// <summary>
/// The person's own settings for Hammock, the same for every project. They change how Hammock looks while
/// working, never what a card looks like, so they live outside projects and are not undone.
/// </summary>
/// <param name="Artboard">How the artboard is drawn.</param>
/// <param name="ArtboardColour">
/// The artboard's colour as <c>#RRGGBB</c> (its outline, or its fill when filled); null for the theme's accent.
/// </param>
/// <param name="CheckForUpdates">Whether Hammock looks for a newer version each time it starts (ADR 0024).</param>
/// <param name="NumberDrag">Which way number boxes are dragged.</param>
/// <param name="ShowRulers">Whether the design canvas has rulers along its top and left (View menu).</param>
/// <param name="ShowGuides">Whether templates' ruler guides show, and snap (View menu).</param>
/// <param name="LockGuides">Whether ruler guides stay put, so clicks go to the layers under them (View menu).</param>
/// <param name="ShowNodeEditor">Whether the node panel shows under the design canvas (View menu, Phase 5).</param>
/// <param name="ShowWirePictures">Whether the node panel shows the picture on each wire between nodes.</param>
/// <param name="TiltDrag">Which way a card tips in the 3D window when it is dragged up or down.</param>
/// <param name="CardSways">Whether the card in the 3D window sways when it is left alone.</param>
/// <param name="NotKeywords">Words the Keywords panel suggested and was told not to suggest again.</param>
public sealed record UserPreferences(
    ArtboardStyle Artboard = ArtboardStyle.Outline,
    string? ArtboardColour = null,
    bool CheckForUpdates = true,
    NumberDrag NumberDrag = NumberDrag.UpDown,
    bool ShowRulers = true,
    bool ShowGuides = true,
    bool LockGuides = false,
    bool ShowNodeEditor = false,
    bool ShowWirePictures = true,
    TiltDrag TiltDrag = TiltDrag.WithPointer,
    bool CardSways = true,
    [property: JsonConverter(typeof(WordListConverter))] ValueList<string> NotKeywords = default)
{
    public static UserPreferences Default { get; } = new();

    /// <summary>Whether <paramref name="text"/> is a screen colour written <c>#RRGGBB</c>.</summary>
    public static bool IsColour(string? text) =>
        text is ['#', .. var hex] && hex.Length == 6 && int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _);
}

/// <summary>
/// Keeps <see cref="UserPreferences"/> in a small JSON file in the settings folder, or only in memory when there
/// is no file (tests). A missing or damaged file, or a value that doesn't read, falls back to the default: a
/// preference is never worth an error.
/// </summary>
public sealed class PreferencesStore
{
    private readonly string? _file;

    public PreferencesStore(string? file)
    {
        if (file is not null && !Path.IsPathFullyQualified(file))
        {
            throw new ArgumentException("The preferences file needs a full path.", nameof(file));
        }

        _file = file;
        Current = file is null ? UserPreferences.Default : Load(file);
    }

    public UserPreferences Current { get; private set; }

    public event EventHandler? Changed;

    /// <summary>Takes new preferences, saves them and tells whoever shows them.</summary>
    public void Set(UserPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        var clean = Clean(preferences);
        if (clean == Current)
        {
            return;
        }

        Current = clean;
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static UserPreferences Clean(UserPreferences p) => p with
    {
        Artboard = Enum.IsDefined(p.Artboard) ? p.Artboard : ArtboardStyle.Outline,
        ArtboardColour = UserPreferences.IsColour(p.ArtboardColour) ? p.ArtboardColour!.ToUpperInvariant() : null,
        NumberDrag = Enum.IsDefined(p.NumberDrag) ? p.NumberDrag : NumberDrag.UpDown,
        TiltDrag = Enum.IsDefined(p.TiltDrag) ? p.TiltDrag : TiltDrag.WithPointer,
    };

    private static UserPreferences Load(string file)
    {
        try
        {
            return File.Exists(file)
                ? Clean(JsonSerializer.Deserialize(File.ReadAllBytes(file), PreferencesContext.Default.UserPreferences) ?? UserPreferences.Default)
                : UserPreferences.Default;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return UserPreferences.Default;
        }
    }

    private void Save()
    {
        if (_file is null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_file))!);
            var temp = _file + ".tmp";
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(Current, PreferencesContext.Default.UserPreferences));
            File.Move(temp, _file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Kept for this session all the same; failing to store a preference must never get in the way.
        }
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(UserPreferences))]
internal sealed partial class PreferencesContext : JsonSerializerContext;

/// <summary>A list of words as a JSON array of strings.</summary>
internal sealed class WordListConverter : JsonConverter<ValueList<string>>
{
    public override ValueList<string> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException();
        }

        var words = new List<string>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            words.Add(reader.TokenType == JsonTokenType.String ? reader.GetString()! : throw new JsonException());
        }

        return [.. words];
    }

    public override void Write(Utf8JsonWriter writer, ValueList<string> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var word in value)
        {
            writer.WriteStringValue(word);
        }

        writer.WriteEndArray();
    }
}
