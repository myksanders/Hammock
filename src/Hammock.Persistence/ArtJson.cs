using System.Text.Json;
using Hammock.Model;

namespace Hammock.Persistence;

/// <summary>
/// Card art links in the files (format 5). <c>project.json</c> holds the art folder and pattern:
/// <code>"art": {"folder": "D:\\Art\\Game", "pattern": [{"field": "…"}, ".png"]}</code>
/// and a card file holds the card's own link and placement, when it has them:
/// <code>"art": {"file": "promos/dragon.png", "offset": ["-2mm", "0mm"], "scale": 0.8}</code>
/// <c>"file"</c> is inside the art folder; <c>"path"</c> is a full path anywhere else. Each key is left out when unused.
/// </summary>
internal static class ArtJson
{
    public static void WriteSource(Utf8JsonWriter w, ArtSource source)
    {
        if (source.IsNone)
        {
            return;
        }

        w.WriteStartObject("art");
        if (source.Folder is { } folder)
        {
            w.WriteString("folder", folder);
        }

        if (!source.Pattern.IsEmpty)
        {
            TemplateJson.WriteContent(w, "pattern", source.Pattern);
        }

        w.WriteEndObject();
    }

    public static ArtSource ReadSource(Reader project)
    {
        if (!project.Has("art"))
        {
            return ArtSource.None;
        }

        var art = project.Object(project.Json["art"], "art");
        return new ArtSource(
            art.Has("folder") ? art.String("folder") : null,
            art.Has("pattern") ? TemplateJson.ReadContent(art, "pattern") : []);
    }

    public static void WriteCard(Utf8JsonWriter w, CardArt? card)
    {
        if (card is null)
        {
            return;
        }

        w.WriteStartObject("art");
        if (card.File is { } file)
        {
            w.WriteString(file.InArtFolder ? "file" : "path", file.Path);
        }

        if (card.Crop is { } crop)
        {
            TemplateJson.WritePoint(w, "offset", crop.Offset);
            w.WriteNumber("scale", crop.Scale);
        }

        w.WriteEndObject();
    }

    public static CardArt? ReadCard(Reader card)
    {
        if (!card.Has("art"))
        {
            return null;
        }

        var art = card.Object(card.Json["art"], "art");
        if (art.Has("file") && art.Has("path"))
        {
            throw art.Fail("\"art\" has both a \"file\" and a \"path\".");
        }

        var file = art.Has("file") ? new ArtFile(art.String("file"), InArtFolder: true)
            : art.Has("path") ? new ArtFile(art.String("path"), InArtFolder: false)
            : null;
        var crop = art.Has("offset") || art.Has("scale")
            ? new ArtCrop(TemplateJson.ReadPoint(art, art.Json["offset"], "offset"), art.Double("scale"))
            : null;
        return new CardArt(file, crop);
    }
}
