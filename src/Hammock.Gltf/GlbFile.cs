using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text.Json;
using Hammock.Model.Units;
using Hammock.Rendering;

namespace Hammock.Gltf;

/// <summary>
/// A card as a 3D file (ADR 0063): glTF 2.0 in one binary file, with the card at its real size, its rounded corners and thickness, and its
/// front, back and edge as materials with their pictures in them. Foil is metal and gloss a clear coat, as glTF knows them.
/// </summary>
public static class GlbFile
{
    private const int TriangleIndices = 34963;
    private const int VertexData = 34962;

    /// <summary>The pictures of one side as glTF takes them, as PNG files; what a side has no use for is null.</summary>
    /// <param name="Colour">Its colours, tinted by the foil's metal and rainbow.</param>
    /// <param name="MetalRoughness">Roughness in green and metal in blue; null where all is paper.</param>
    /// <param name="Normals">Relief and the foil's facets.</param>
    /// <param name="ClearCoat">Varnish, in red.</param>
    /// <param name="ClearCoatNormals">Relief alone: varnish lies smooth over the facets.</param>
    /// <param name="Across">How much of the pictures' width the card is: they end on a whole pixel, the card may not.</param>
    /// <param name="Down">As <paramref name="Across"/>, of their height.</param>
    public sealed record Side(byte[] Colour, byte[]? MetalRoughness, byte[]? Normals, byte[]? ClearCoat, byte[]? ClearCoatNormals, double Across, double Down)
    {
        public static Side Of(CardMaps maps)
        {
            ArgumentNullException.ThrowIfNull(maps);
            var normals = maps.HasRelief || maps.HasPattern ? Colours(maps.Normals(NormalStyle.OpenGl, withPattern: true)) : null;
            return new Side(
                PngFiles.Encode(maps.BaseColour(withPattern: true), maps.Width, maps.Height, 3, maps.Dpi, colours: true),
                maps.HasFoil ? Colours(Packed(maps, null, maps.Roughness(withGloss: false), maps.Metallic())) : null,
                normals,
                maps.HasGloss ? Colours(Packed(maps, maps.ClearCoat(), null, null)) : null,
                !maps.HasGloss || !maps.HasRelief ? null : maps.HasPattern ? Colours(maps.Normals(NormalStyle.OpenGl, withPattern: false)) : normals,
                maps.Size.Width.Inches * maps.Dpi / maps.Width,
                maps.Size.Height.Inches * maps.Dpi / maps.Height);

            byte[] Colours(byte[] rgb) => PngFiles.Encode(rgb, maps.Width, maps.Height, 3, maps.Dpi);
        }

        private static byte[] Packed(CardMaps maps, byte[]? red, byte[]? green, byte[]? blue)
        {
            var rgb = new byte[maps.Width * maps.Height * 3];
            for (var i = 0; i < maps.Width * maps.Height; i++)
            {
                (rgb[i * 3], rgb[(i * 3) + 1], rgb[(i * 3) + 2]) = (red?[i] ?? 0, green?[i] ?? 0, blue?[i] ?? 0);
            }

            return rgb;
        }
    }

    /// <summary>The card called <paramref name="name"/>; without a <paramref name="back"/> it is blank paper.</summary>
    public static byte[] Write(string name, PhysicalSize size, Length corners, Length thickness, Side front, Side? back)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(front);
        var solid = CardSolid.Of(size, corners, thickness);
        using var data = new Data();
        using var json = new MemoryStream();
        using (var w = new Utf8JsonWriter(json))
        {
            w.WriteStartObject();
            w.WriteStartObject("asset");
            w.WriteString("version", "2.0");
            w.WriteString("generator", "Hammock");
            w.WriteEndObject();
            if (front.ClearCoat is not null || back?.ClearCoat is not null)
            {
                w.WriteStartArray("extensionsUsed");
                w.WriteStringValue("KHR_materials_clearcoat");
                w.WriteEndArray();
            }

            w.WriteNumber("scene", 0);
            w.WriteStartArray("scenes");
            w.WriteStartObject();
            Numbers(w, "nodes", 0);
            w.WriteEndObject();
            w.WriteEndArray();
            w.WriteStartArray("nodes");
            w.WriteStartObject();
            w.WriteString("name", name);
            w.WriteNumber("mesh", 0);
            w.WriteEndObject();
            w.WriteEndArray();

            w.WriteStartArray("meshes");
            w.WriteStartObject();
            w.WriteString("name", name);
            w.WriteStartArray("primitives");
            Primitive(w, data, solid.Front, 0, front);
            Primitive(w, data, solid.Back, 1, back);
            Primitive(w, data, solid.Edge, 2, null);
            w.WriteEndArray();
            w.WriteEndObject();
            w.WriteEndArray();

            w.WriteStartArray("materials");
            Material(w, data, name + " front", front);
            Material(w, data, name + " back", back);
            Material(w, data, name + " edge", null);
            w.WriteEndArray();
            data.WriteTo(w);
            w.WriteEndObject();
        }

        return Pack(json.ToArray(), data.Bytes);
    }

    private static void Primitive(Utf8JsonWriter w, Data data, CardSolid.Surface surface, int material, Side? pictures)
    {
        w.WriteStartObject();
        w.WriteStartObject("attributes");
        w.WriteNumber("POSITION", data.Floats(surface.Positions, 3, limits: true));
        w.WriteNumber("NORMAL", data.Floats(surface.Normals, 3));
        if (pictures is not null && surface is { Tangents: { } tangents, Places: { } places })
        {
            // Tangents only say something where a normal map does.
            if (pictures.Normals is not null)
            {
                w.WriteNumber("TANGENT", data.Floats(tangents, 4));
            }

            w.WriteNumber("TEXCOORD_0", data.Floats([.. places.Select((p, i) => (float)(p * (i % 2 == 0 ? pictures.Across : pictures.Down)))], 2));
        }

        w.WriteEndObject();
        w.WriteNumber("indices", data.Triangles(surface.Triangles));
        w.WriteNumber("material", material);
        w.WriteEndObject();
    }

    private static void Material(Utf8JsonWriter w, Data data, string name, Side? side)
    {
        w.WriteStartObject();
        w.WriteString("name", name);
        w.WriteStartObject("pbrMetallicRoughness");
        if (side is null)
        {
            // Bare paper.
            Numbers(w, "baseColorFactor", 0.82, 0.81, 0.78, 1);
        }
        else
        {
            Texture(w, "baseColorTexture", data.Picture(side.Colour));
        }

        if (side?.MetalRoughness is { } metal)
        {
            Texture(w, "metallicRoughnessTexture", data.Picture(metal));
        }
        else
        {
            w.WriteNumber("metallicFactor", 0);
            w.WriteNumber("roughnessFactor", side is null ? 0.8 : Math.Round(CardMaps.PaperRoughness, 2));
        }

        w.WriteEndObject();
        if (side?.Normals is { } normals)
        {
            Texture(w, "normalTexture", data.Picture(normals));
        }

        if (side?.ClearCoat is { } coat)
        {
            w.WriteStartObject("extensions");
            w.WriteStartObject("KHR_materials_clearcoat");
            w.WriteNumber("clearcoatFactor", 1);
            Texture(w, "clearcoatTexture", data.Picture(coat));
            w.WriteNumber("clearcoatRoughnessFactor", Math.Round(CardMaps.GlossRoughness, 2));
            if (side.ClearCoatNormals is { } relief)
            {
                Texture(w, "clearcoatNormalTexture", data.Picture(relief));
            }

            w.WriteEndObject();
            w.WriteEndObject();
        }

        w.WriteEndObject();
    }

    private static void Texture(Utf8JsonWriter w, string name, int index)
    {
        w.WriteStartObject(name);
        w.WriteNumber("index", index);
        w.WriteEndObject();
    }

    private static void Numbers(Utf8JsonWriter w, string name, params ReadOnlySpan<double> values)
    {
        w.WriteStartArray(name);
        foreach (var value in values)
        {
            w.WriteNumberValue(value);
        }

        w.WriteEndArray();
    }

    // A header, the description padded with spaces, and the numbers and pictures padded with zeros.
    private static byte[] Pack(byte[] json, byte[] bytes)
    {
        var (first, second) = ((json.Length + 3) & ~3, (bytes.Length + 3) & ~3);
        var file = new byte[12 + 8 + first + 8 + second];
        var at = file.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(at, 0x46546C67); // "glTF"
        BinaryPrimitives.WriteUInt32LittleEndian(at[4..], 2);
        BinaryPrimitives.WriteUInt32LittleEndian(at[8..], (uint)file.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(at[12..], (uint)first);
        BinaryPrimitives.WriteUInt32LittleEndian(at[16..], 0x4E4F534A); // "JSON"
        at.Slice(20, first).Fill((byte)' ');
        json.CopyTo(at[20..]);
        at = at[(20 + first)..];
        BinaryPrimitives.WriteUInt32LittleEndian(at, (uint)second);
        BinaryPrimitives.WriteUInt32LittleEndian(at[4..], 0x004E4942); // "BIN"
        bytes.CopyTo(at[8..]);
        return file;
    }

    // The numbers and pictures of the file, and where each lies.
    private sealed class Data : IDisposable
    {
        private readonly MemoryStream _bytes = new();
        private readonly List<(long Start, int Length, int? Use)> _views = [];
        private readonly List<(int View, int Type, int Count, string Shape, float[]? Least, float[]? Most)> _accessors = [];
        private readonly List<(byte[] Png, int View)> _pictures = [];

        public byte[] Bytes => _bytes.ToArray();

        public void Dispose() => _bytes.Dispose();

        public int Floats(float[] values, int each, bool limits = false)
        {
            var view = View(MemoryMarshal.AsBytes<float>(values), VertexData);
            var (least, most) = limits
                ? (Limit((a, b) => MathF.Min(a, b)), Limit((a, b) => MathF.Max(a, b)))
                : (null, (float[]?)null);
            _accessors.Add((view, 5126, values.Length / each, each switch { 2 => "VEC2", 3 => "VEC3", _ => "VEC4" }, least, most));
            return _accessors.Count - 1;

            float[] Limit(Func<float, float, float> of) => [.. Enumerable.Range(0, each).Select(c => values.Where((_, i) => i % each == c).Aggregate(of))];
        }

        public int Triangles(ushort[] values)
        {
            _accessors.Add((View(MemoryMarshal.AsBytes<ushort>(values), TriangleIndices), 5123, values.Length, "SCALAR", null, null));
            return _accessors.Count - 1;
        }

        // One picture used twice is in the file once.
        public int Picture(byte[] png)
        {
            var known = _pictures.FindIndex(p => ReferenceEquals(p.Png, png));
            if (known >= 0)
            {
                return known;
            }

            _pictures.Add((png, View(png, null)));
            return _pictures.Count - 1;
        }

        public void WriteTo(Utf8JsonWriter w)
        {
            if (_pictures.Count > 0)
            {
                List(w, "textures", _pictures, (_, i) =>
                {
                    w.WriteNumber("sampler", 0);
                    w.WriteNumber("source", i);
                });
                List(w, "images", _pictures, (p, _) =>
                {
                    w.WriteString("mimeType", "image/png");
                    w.WriteNumber("bufferView", p.View);
                });

                // Smooth when near and far, and never repeating, so an edge doesn't take colour from the opposite one.
                List(w, "samplers", [0], (_, _) =>
                {
                    w.WriteNumber("magFilter", 9729);
                    w.WriteNumber("minFilter", 9987);
                    w.WriteNumber("wrapS", 33071);
                    w.WriteNumber("wrapT", 33071);
                });
            }

            List(w, "accessors", _accessors, (a, _) =>
            {
                w.WriteNumber("bufferView", a.View);
                w.WriteNumber("componentType", a.Type);
                w.WriteNumber("count", a.Count);
                w.WriteString("type", a.Shape);
                if (a is { Least: { } least, Most: { } most })
                {
                    Limits("min", least);
                    Limits("max", most);
                }
            });
            List(w, "bufferViews", _views, (v, _) =>
            {
                w.WriteNumber("buffer", 0);
                w.WriteNumber("byteOffset", v.Start);
                w.WriteNumber("byteLength", v.Length);
                if (v.Use is { } use)
                {
                    w.WriteNumber("target", use);
                }
            });
            List(w, "buffers", [0], (_, _) => w.WriteNumber("byteLength", _bytes.Length));

            void Limits(string name, float[] values)
            {
                w.WriteStartArray(name);
                foreach (var value in values)
                {
                    w.WriteNumberValue(value);
                }

                w.WriteEndArray();
            }
        }

        private static void List<T>(Utf8JsonWriter w, string name, List<T> items, Action<T, int> write)
        {
            w.WriteStartArray(name);
            for (var i = 0; i < items.Count; i++)
            {
                w.WriteStartObject();
                write(items[i], i);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        private int View(ReadOnlySpan<byte> bytes, int? use)
        {
            while (_bytes.Length % 4 != 0)
            {
                _bytes.WriteByte(0);
            }

            _views.Add((_bytes.Length, bytes.Length, use));
            _bytes.Write(bytes);
            return _views.Count - 1;
        }
    }
}
