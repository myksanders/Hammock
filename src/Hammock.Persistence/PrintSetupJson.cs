using System.Text.Json;
using Hammock.Model;
using Hammock.Model.Printing;
using Hammock.Model.Units;

namespace Hammock.Persistence;

/// <summary>
/// A project's own print setups in project.json (format 13, ADR 0041). Every setting is written, in a fixed order, so
/// a file says exactly how it prints whatever later Hammocks choose as defaults.
/// </summary>
internal static class PrintSetupJson
{
    private static readonly Dictionary<string, SheetOrientation> Orientations = new()
    {
        ["portrait"] = SheetOrientation.Portrait,
        ["landscape"] = SheetOrientation.Landscape,
    };

    private static readonly Dictionary<string, CardSpacing> Spacings = new()
    {
        ["touching"] = CardSpacing.Touching,
        ["gaps"] = CardSpacing.Gaps,
    };

    private static readonly Dictionary<string, BackPrinting> Backs = new()
    {
        ["none"] = BackPrinting.None,
        ["followingPage"] = BackPrinting.FollowingPage,
        ["longEdge"] = BackPrinting.LongEdge,
        ["shortEdge"] = BackPrinting.ShortEdge,
    };

    public static void Write(Utf8JsonWriter w, PrintSetup setup)
    {
        w.WriteStartObject();
        w.WriteString("id", setup.Id.ToString());
        w.WriteString("name", setup.Name);
        if (setup.Paper is { } paper)
        {
            w.WriteString("paperWidth", LengthText.FormatExact(paper.Width));
            w.WriteString("paperHeight", LengthText.FormatExact(paper.Height));
        }
        else
        {
            w.WriteNull("paperWidth");
            w.WriteNull("paperHeight");
        }

        w.WriteString("orientation", Name(Orientations, setup.Orientation));
        w.WriteStartObject("margins");
        w.WriteString("top", LengthText.FormatExact(setup.Margins.Top));
        w.WriteString("right", LengthText.FormatExact(setup.Margins.Right));
        w.WriteString("bottom", LengthText.FormatExact(setup.Margins.Bottom));
        w.WriteString("left", LengthText.FormatExact(setup.Margins.Left));
        w.WriteEndObject();
        WriteCount(w, "columns", setup.Columns);
        WriteCount(w, "rows", setup.Rows);
        w.WriteString("spacing", Name(Spacings, setup.Spacing));
        w.WriteString("gutter", LengthText.FormatExact(setup.Gutter));
        if (setup.Bleed is { } bleed)
        {
            w.WriteString("bleed", LengthText.FormatExact(bleed));
        }
        else
        {
            w.WriteNull("bleed");
        }

        w.WriteStartObject("cropMarks");
        w.WriteBoolean("show", setup.Marks.Show);
        w.WriteString("length", LengthText.FormatExact(setup.Marks.Size));
        w.WriteString("offset", LengthText.FormatExact(setup.Marks.Offset));
        w.WriteString("weight", LengthText.FormatExact(setup.Marks.Weight));
        w.WriteEndObject();
        w.WriteString("backs", Name(Backs, setup.Backs));
        w.WriteString("backOffsetX", LengthText.FormatExact(setup.BackOffsetX));
        w.WriteString("backOffsetY", LengthText.FormatExact(setup.BackOffsetY));
        if (setup.Profile is { } profile)
        {
            w.WriteString("profile", profile);
        }
        else
        {
            w.WriteNull("profile");
        }

        w.WriteNumber("pictureResolution", setup.PictureResolution);
        WriteCount(w, "inkLimit", setup.InkLimit); // format 18
        w.WriteStartArray("sets");
        foreach (var set in setup.Sets)
        {
            w.WriteStringValue(set.ToString());
        }

        w.WriteEndArray();
        if (setup.Only is { } only)
        {
            w.WriteStartObject("only");
            TemplateJson.WriteCondition(w, only);
            w.WriteEndObject();
        }
        else
        {
            w.WriteNull("only");
        }

        if (setup.Copies is { } copies)
        {
            w.WriteString("copies", copies.ToString());
        }
        else
        {
            w.WriteNull("copies");
        }

        w.WriteBoolean("slug", setup.Slug);
        w.WriteEndObject();
    }

    public static PrintSetup Read(Reader r, Schema schema)
    {
        PhysicalSize? paper = IsNull(r, "paperWidth") && IsNull(r, "paperHeight")
            ? null
            : Size(r, r.AnyLength("paperWidth"), r.AnyLength("paperHeight"));
        var margins = r.Object(r.Json["margins"], "margins");
        var marks = r.Object(r.Json["cropMarks"], "cropMarks");
        return new PrintSetup(new PrintSetupId(Guid(r, "id")), r.String("name"))
        {
            Paper = paper,
            Orientation = r.Name("orientation", Orientations),
            Margins = new PageMargins(margins.AnyLength("top"), margins.AnyLength("right"), margins.AnyLength("bottom"), margins.AnyLength("left")),
            Columns = Count(r, "columns"),
            Rows = Count(r, "rows"),
            Spacing = r.Name("spacing", Spacings),
            Gutter = r.AnyLength("gutter"),
            Bleed = IsNull(r, "bleed") ? null : r.AnyLength("bleed"),
            Marks = new CropMarks(marks.Bool("show"), marks.AnyLength("length"), marks.AnyLength("offset"), marks.AnyLength("weight")),
            Backs = r.Name("backs", Backs),
            BackOffsetX = r.AnyLength("backOffsetX"),
            BackOffsetY = r.AnyLength("backOffsetY"),
            Profile = IsNull(r, "profile") ? null : r.String("profile"),
            PictureResolution = r.Int("pictureResolution"),
            InkLimit = Count(r, "inkLimit"),
            Sets = [.. r.Array("sets").Select((node, i) => new SetId(System.Guid.ParseExact(r.StringValue(node, $"sets[{i}]"), "N")))],
            Only = IsNull(r, "only") ? null : TemplateJson.ReadCondition(r.Object(r.Json["only"], "only"), schema),
            Copies = IsNull(r, "copies") ? null : r.FieldId("copies"),
            Slug = r.Bool("slug"),
        };
    }

    private static PhysicalSize Size(Reader r, Length width, Length height) =>
        width > Length.Zero && height > Length.Zero ? new PhysicalSize(width, height) : throw r.Fail($"A paper of {width} × {height} has no size.");

    private static System.Guid Guid(Reader r, string key) =>
        System.Guid.TryParseExact(r.String(key), "N", out var id) ? id : throw r.Fail($"\"{key}\" should be an ID.");

    private static bool IsNull(Reader r, string key) =>
        r.Has(key) ? r.Json[key] is null : throw r.Fail($"\"{key}\" is missing.");

    private static void WriteCount(Utf8JsonWriter w, string key, int? count)
    {
        if (count is { } n)
        {
            w.WriteNumber(key, n);
        }
        else
        {
            w.WriteNull(key);
        }
    }

    private static int? Count(Reader r, string key) => IsNull(r, key) ? null : r.Int(key);

    private static string Name<T>(Dictionary<string, T> names, T value)
        where T : struct, Enum =>
        names.First(n => n.Value.Equals(value)).Key;
}
