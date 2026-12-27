using System.Buffers.Binary;
using System.Text.Json.Nodes;
using Hammock.Model.Templates;
using Hammock.Rendering;
using SkiaSharp;
using static Hammock.Rendering.Tests.FinishedCards;

namespace Hammock.Gltf.Tests;

/// <summary>A card as an object for a 3D program (ADR 0063).</summary>
public sealed class GlbFileTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(10)] // half the card's width: its ends are round
    [InlineData(99)] // no rounder than that
    public void The_object_is_closed_and_faces_outwards(double corners)
    {
        var solid = CardSolid.Of(Size, Mm((decimal)corners), Mm(0.4m));

        var volume = 0.0;
        foreach (var surface in (CardSolid.Surface[])[solid.Front, solid.Back, solid.Edge])
        {
            foreach (var t in surface.Triangles.Chunk(3))
            {
                var (a, b, c) = (Point(surface.Positions, t[0]), Point(surface.Positions, t[1]), Point(surface.Positions, t[2]));
                var facing = System.Numerics.Vector3.Cross(b - a, c - a);
                Assert.True(facing.Length() > 0 || corners >= 10, "a triangle without a surface");
                Assert.All(t, v => Assert.True(System.Numerics.Vector3.Dot(facing, Point(surface.Normals, v)) >= 0, "wound the wrong way round"));
                volume += System.Numerics.Vector3.Dot(a, System.Numerics.Vector3.Cross(b, c)) / 6; // right only when nothing is open
            }
        }

        var radius = Math.Min(corners, 10);
        Assert.Equal((600 - ((4 - Math.PI) * radius * radius)) * 0.4, volume * 1e9, 0.4);

        static System.Numerics.Vector3 Point(float[] values, int at) => new(values[at * 3], values[(at * 3) + 1], values[(at * 3) + 2]);
    }

    [Fact]
    public void The_glb_holds_the_card_at_its_real_size_in_metres_with_foil_as_metal_and_gloss_as_a_clear_coat()
    {
        var front = Maps(ProjectFinishes.Default, Box(2, 2, 8, 8, Red, Foil), Box(2, 12, 8, 8, Red, Gloss), Box(12, 12, 6, 8, Red, Raised));
        var back = Maps(null);
        var file = GlbFile.Write("Gob\"lin", Size, Mm(3), Mm(0.4m), GlbFile.Side.Of(front), GlbFile.Side.Of(back));

        Assert.Equal(0x46546C67u, BinaryPrimitives.ReadUInt32LittleEndian(file));
        Assert.Equal((uint)file.Length, BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(8)));
        var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(12));
        var json = JsonNode.Parse(file.AsSpan(20, length))!;
        var data = file[(20 + length + 8)..];
        Assert.Equal((int)json["buffers"]![0]!["byteLength"]!, data.Length, 3.0);
        Assert.Equal("Gob\"lin", (string)json["nodes"]![0]!["name"]!);

        var primitives = json["meshes"]![0]!["primitives"]!.AsArray();
        Assert.Equal(3, primitives.Count);
        var place = json["accessors"]![(int)primitives[0]!["attributes"]!["POSITION"]!]!;
        Assert.Equal([-0.01, -0.015, 0.0002], place["min"]!.AsArray().Select(v => Math.Round((double)v!, 6)));
        Assert.Equal([0.01, 0.015, 0.0002], place["max"]!.AsArray().Select(v => Math.Round((double)v!, 6)));

        var (printed, plain, edge) = (json["materials"]![0]!, json["materials"]![1]!, json["materials"]![2]!);
        Assert.NotNull(printed["pbrMetallicRoughness"]!["metallicRoughnessTexture"]);
        Assert.NotNull(printed["normalTexture"]);
        var coat = printed["extensions"]!["KHR_materials_clearcoat"]!;
        Assert.Equal((int)printed["normalTexture"]!["index"]!, (int)coat["clearcoatNormalTexture"]!["index"]!); // in the file once
        Assert.Equal(0, (int)plain["pbrMetallicRoughness"]!["metallicFactor"]!);
        Assert.Null(plain["normalTexture"]);
        Assert.Null(plain["extensions"]);
        Assert.Null(edge["pbrMetallicRoughness"]!["baseColorTexture"]);

        Assert.Equal(5, json["images"]!.AsArray().Count); // colour, metal, normals and coat of the front, colour of the back
        foreach (var image in json["images"]!.AsArray())
        {
            var view = json["bufferViews"]![(int)image!["bufferView"]!]!;
            using var picture = SKBitmap.Decode(data.AsSpan((int)view["byteOffset"]!, (int)view["byteLength"]!));
            Assert.Equal((200, 300), (picture.Width, picture.Height));
        }
    }

    [Fact]
    public void A_glb_without_gloss_asks_nothing_special_of_a_program()
    {
        var file = GlbFile.Write("Plain", Size, Mm(3), Mm(0.3m), GlbFile.Side.Of(Maps(null)), null);
        var json = JsonNode.Parse(file.AsSpan(20, (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(12))))!;

        Assert.Null(json["extensionsUsed"]);
        Assert.Null(json["materials"]![1]!["pbrMetallicRoughness"]!["baseColorTexture"]); // a back nobody designed is blank
    }

    [Fact]
    public void A_side_without_finishes_brings_only_its_colours()
    {
        var side = GlbFile.Side.Of(Maps(null, Box(2, 2, 8, 8, Red)));

        Assert.Equal((null, null, null, null), (side.MetalRoughness, side.Normals, side.ClearCoat, side.ClearCoatNormals));
    }
}
