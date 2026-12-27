using System.Globalization;
using System.Text.RegularExpressions;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Rendering;
using Hammock.Rendering.Tests;

namespace Hammock.Print.Tests;

public sealed class PrintDocumentTests : IDisposable
{
    private static readonly DateTimeOffset Made = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private readonly ReferenceCards.Sources _sources = new();

    public void Dispose() => _sources.Dispose();

    private PdfReader Print(params Template[] templates)
    {
        var document = new PrintDocument("Reference cards", Made);
        foreach (var template in templates)
        {
            document.AddCard(CardEvaluator.Evaluate(template, ReferenceCards.Card("Unit", 1)), _sources);
        }

        using var output = new MemoryStream();
        document.Save(output);
        return new PdfReader(output.ToArray());
    }

    [Fact]
    public void Each_card_is_a_page_with_its_trim_and_bleed_boxes()
    {
        var pdf = Print(ReferenceCards.Shapes(), ReferenceCards.Pictures());

        Assert.Equal(2, pdf.Pages.Count());
        var page = pdf.Pages.First();
        var trim = PdfReader.Numbers(Regex.Match(page, @"/TrimBox (\[[^\]]*\])").Groups[1].Value);
        var bleed = PdfReader.Numbers(Regex.Match(page, @"/BleedBox (\[[^\]]*\])").Groups[1].Value);

        // A 63 × 88 mm card with 3 mm of bleed.
        var mm = 72 / 25.4;
        Assert.Equal([0, 0, 69 * mm, 94 * mm], bleed, new Near(0.001));
        Assert.Equal([3 * mm, 3 * mm, 66 * mm, 91 * mm], trim, new Near(0.001));
        Assert.Contains("/MediaBox [0 0 ", page, StringComparison.Ordinal);
    }

    [Fact]
    public void The_file_is_well_formed_every_object_where_the_cross_reference_table_says()
    {
        var pdf = Print(ReferenceCards.Shapes());

        Assert.StartsWith("%PDF-1.6\n", pdf.Text, StringComparison.Ordinal);
        Assert.EndsWith("%%EOF\n", pdf.Text, StringComparison.Ordinal);
        var startxref = int.Parse(Regex.Match(pdf.Text, @"startxref\n(\d+)\n%%EOF\n$").Groups[1].Value, CultureInfo.InvariantCulture);
        Assert.StartsWith("xref\n", pdf.Text[startxref..], StringComparison.Ordinal);
        var entries = Regex.Matches(pdf.Text[startxref..], @"(\d{10}) 00000 n ").Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(pdf.Objects.Count, entries.Count);
        Assert.Equal(pdf.Offsets.OrderBy(o => o.Key).Select(o => o.Value), entries);
        Assert.Contains("/Title (Reference cards)", pdf.Text, StringComparison.Ordinal);
        Assert.Contains("/CreationDate (D:20261222120000Z)", pdf.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Cmyk_colours_print_with_exactly_their_inks()
    {
        var pdf = Print(ReferenceCards.Shapes());
        var content = pdf.AllContent;

        // The star: 0/70/90/0 inside, a 100% black outline (ADR 0007).
        Assert.Contains("0 0.7 0.9 0 k", content, StringComparison.Ordinal);
        Assert.Contains("0 0 0 1 K", content, StringComparison.Ordinal);
    }

    [Fact]
    public void Shapes_stay_vectors_and_a_translucent_group_prints_as_a_transparency_group()
    {
        var pdf = Print(ReferenceCards.Shapes());

        Assert.DoesNotContain(pdf.Objects.Values, o => o.Contains("/Subtype /Image", StringComparison.Ordinal));
        Assert.Contains(pdf.Objects.Values, o => o.Contains("/Group << /S /Transparency /I true >>", StringComparison.Ordinal));
        Assert.Contains(pdf.Objects.Values, o => o.Contains("/ca 0.5 /CA 0.5", StringComparison.Ordinal));
        Assert.Contains(pdf.Objects.Values, o => o.Contains("/ShadingType 3", StringComparison.Ordinal));
        Assert.Contains("[5.6693 2.8346] 0 d", pdf.AllContent, StringComparison.Ordinal); // the 2 mm, 1 mm dashes
    }

    [Fact]
    public void Copies_of_a_shape_print_as_vectors_in_the_ink_they_are_filled_with()
    {
        var template = ReferenceCards.OneNode("shape.copies");
        var star = template.Layers[^1].Id;
        var inks = new CmykColour(0, 20, 60, 10);
        var pdf = Print(template.SetLook(star, template.LookOf(star)! is var look
            ? look with { Nodes = [.. look.Nodes.Select(n => n.Kind == "shape.fill" ? n.Set("Colour", new ColourSetting(inks)) : n)] }
            : null));

        Assert.DoesNotContain(pdf.Objects.Values, o => o.Contains("/Subtype /Image", StringComparison.Ordinal));
        Assert.Contains("0 0.2 0.6 0.1 k", pdf.AllContent, StringComparison.Ordinal);

        // Ten drops: the outline once, painted ten times.
        var copies = pdf.AllContent[pdf.AllContent.IndexOf("0 0.2 0.6 0.1 k", StringComparison.Ordinal)..];
        Assert.Equal(10, Regex.Count(copies, @"cm\n/X1 Do\nQ\n"));
        Assert.Single(pdf.Objects.Values, o => o.Contains("/Subtype /Form", StringComparison.Ordinal) && !o.Contains("/Transparency", StringComparison.Ordinal));
    }

    private static Template With(string kind, params (string Name, LookValue Value)[] settings)
    {
        var template = ReferenceCards.OneNode(kind);
        var star = template.Layers[^1].Id;
        var look = template.LookOf(star)!;
        return template.SetLook(star, look with { Nodes = [.. look.Nodes.Select(n => n.Kind == kind ? settings.Aggregate(n, (m, s) => m.Set(s.Name, s.Value)) : n)] });
    }

    private static bool HasPictures(PdfReader pdf) => pdf.Objects.Values.Any(o => o.Contains("/Subtype /Image", StringComparison.Ordinal));

    private static readonly ColoursSetting Inks = new([new PlacedColour(0, new CmykColour(0, 20, 60, 10)), new PlacedColour(1, new CmykColour(80, 0, 40, 0))]);

    [Fact]
    public void Copies_in_several_colours_print_as_vectors_each_in_its_own_ink()
    {
        var pdf = Print(With("shape.fill-copies", ("Colours", Inks)));
        Assert.False(HasPictures(pdf));
        Assert.Equal(5, Regex.Count(pdf.AllContent, @"0 0\.2 0\.6 0\.1 k\n"));
        Assert.Equal(5, Regex.Count(pdf.AllContent, @"0\.8 0 0\.4 0 k\n"));

        // Mixed on the way from the first to the last, in ink.
        var blended = Print(With("shape.fill-copies", ("Colours", Inks), ("Colour by", new ChoiceSetting("blended"))));
        Assert.False(HasPictures(blended));
        Assert.Equal(10, Regex.Count(blended.AllContent, @" k\nq\n"));
    }

    [Fact]
    public void See_through_copies_print_as_vectors_faded_as_one()
    {
        var pdf = Print(With("shape.fill-copies", ("Colours", Inks), ("Opacity", new NumberSetting(40))));
        Assert.False(HasPictures(pdf));
        Assert.Contains(pdf.Objects.Values, o => o.Contains("/ca 0.4", StringComparison.Ordinal));
        Assert.Contains(pdf.Objects.Values, o => o.Contains("/Transparency", StringComparison.Ordinal));
    }

    [Fact]
    public void A_layer_cut_to_a_shape_stays_in_vectors()
    {
        // As Rough edge does it: the star masked by its own torn outline.
        LookNode input = Node("layer.in"), torn = Node("shape.roughen"), fill = Node("shape.fill"), mask = Node("picture.mask"), output = Node("look.out");
        var template = ReferenceCards.OneNode("shape.roughen");
        var pdf = Print(template.SetLook(template.Layers[^1].Id, new LookGraph([input, torn, fill, mask, output],
        [
            new(input.Id, "Shape", torn.Id, "Shape"), new(torn.Id, "Shape", fill.Id, "Shape"), new(input.Id, "Picture", mask.Id, "Picture"),
            new(fill.Id, "Picture", mask.Id, "Mask"), new(mask.Id, "Picture", output.Id, "Look"),
        ])));
        Assert.False(HasPictures(pdf));
        Assert.Contains("W n", pdf.AllContent, StringComparison.Ordinal);
        Assert.Contains(pdf.Objects.Values, o => o.Contains("/PatternType 2", StringComparison.Ordinal)); // the star's own gradient
    }

    private static LookNode Node(string kind) => new(Model.NodeId.New(), kind, default, []);

    [Theory]
    [InlineData(BuiltInRecipes.Studs)]
    [InlineData(BuiltInRecipes.Sunburst)]
    [InlineData(BuiltInRecipes.Scatter)]
    [InlineData(BuiltInRecipes.Count)]
    [InlineData(BuiltInRecipes.RoughEdge)]
    [InlineData(BuiltInRecipes.Dashes)]
    public void The_ready_made_effects_that_make_many_print_as_vectors_in_the_ink_of_their_colour(string key)
    {
        var ink = new CmykColour(0, 20, 60, 10);
        var recipe = BuiltInRecipes.All.Single(r => r.Key == key).Recipe;
        (string, LookValue) colour = recipe.Settings.Any(s => s.Name == "Colours")
            ? ("Colours", new ColoursSetting([new PlacedColour(0, ink)]))
            : (key == BuiltInRecipes.RoughEdge ? "Rim colour" : "Colour", new ColourSetting(ink));
        var pdf = Print(ReferenceCards.OneEffect(key, 11, colour));

        Assert.False(HasPictures(pdf));
        Assert.Contains("0 0.2 0.6 0.1 k", pdf.AllContent, StringComparison.Ordinal);
        Assert.Contains(pdf.Objects.Values, o => o.Contains("/PatternType 2", StringComparison.Ordinal)); // the star under it, with its own gradient
    }

    [Theory]
    [InlineData(BuiltInRecipes.FoilEdge)]
    [InlineData(BuiltInRecipes.FoilSparkle)]
    public void The_ready_made_foil_prints_in_the_ink_of_its_colour_over_the_layer_in_vectors(string key)
    {
        var pdf = Print(ReferenceCards.OneEffect(key, 11, ("Colour", new ColourSetting(new CmykColour(0, 20, 60, 10)))));

        Assert.Contains("0 0.2 0.6 0.1 k", pdf.AllContent, StringComparison.Ordinal);
        Assert.Contains(pdf.Objects.Values, o => o.Contains("/PatternType 2", StringComparison.Ordinal));
    }

    [Fact]
    public void A_layer_that_is_only_raised_prints_as_it_would_without()
    {
        var raised = ReferenceCards.OneEffect(BuiltInRecipes.Raised);
        var star = raised.Layers[^1].Id;

        Assert.False(HasPictures(Print(raised)));
        Assert.Equal(Print(raised.SetLook(star, null)).AllContent, Print(raised).AllContent);
    }

    [Fact]
    public void Two_thousand_copies_on_many_cards_make_a_small_file()
    {
        var many = With("shape.fill-copies", ("Colours", Inks));
        var star = many.Layers[^1].Id;
        var look = many.LookOf(star)!;
        many = many.SetLook(star, look with { Nodes = [.. look.Nodes.Select(n => n.Kind == "points.edge" ? n.Set("Count", new NumberSetting(2000)) : n)] });
        var pdf = Print(many, many, many);
        Assert.Single(pdf.Objects.Values, o => o.Contains("/Subtype /Form", StringComparison.Ordinal) && !o.Contains("/Transparency", StringComparison.Ordinal));
        Assert.Equal(6000, Regex.Count(pdf.AllContent, @" Do\n"));
    }

    [Fact]
    public void A_gradient_midpoint_off_halfway_is_drawn_exactly_as_a_curve()
    {
        var stops = new GradientStop[] { new(0, RgbColour.Black) { Midpoint = 0.25 }, new(1, RgbColour.White) };
        var template = ReferenceCards.Card(
            new RectangleLayer(new Model.LayerId(Guid.NewGuid()), "Blend", Transform.Identity, 1, true, false,
                new LinearGradient(LengthPoint.Mm(0, 0), LengthPoint.Mm(63, 0), [.. stops]), null, Length.Millimetre(63), Length.Millimetre(88)));

        var pdf = Print(template);

        // Half and half at a quarter of the way: t^n = ½ at t = ¼, so n = ½.
        Assert.Contains(pdf.Objects.Values, o => o.Contains("/FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 1 1] /N 0.5", StringComparison.Ordinal));
    }

    [Fact]
    public void A_picture_shown_on_several_cards_is_written_once_and_keeps_its_pixels()
    {
        var pdf = Print(ReferenceCards.Pictures(), ReferenceCards.Pictures());

        var images = pdf.Objects.Values.Where(o => o.Contains("/Subtype /Image", StringComparison.Ordinal) && o.Contains("/DeviceRGB", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, images.Count); // the art and the gem, each once
        Assert.Contains(images, i => i.Contains($"/Width {ReferenceCards.Art().Width} ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_look_the_same_on_every_card_is_drawn_and_written_once_and_one_that_differs_by_card_is_not()
    {
        static int Pictures(Template template, int cards)
        {
            var document = new PrintDocument("Looks", Made);
            foreach (var n in Enumerable.Range(1, cards))
            {
                document.AddCard(CardEvaluator.Evaluate(template, ReferenceCards.Card("Unit", n))!, new ReferenceCards.Sources());
            }

            using var output = new MemoryStream();
            document.Save(output);
            return new PdfReader(output.ToArray()).Objects.Values.Count(o => o.Contains("/Subtype /Image", StringComparison.Ordinal));
        }

        var (bevel, noise) = (ReferenceCards.OneEffect(BuiltInRecipes.Bevel), ReferenceCards.OneNode("picture.noise"));
        Assert.NotEqual(0, Pictures(bevel, 1));
        Assert.Equal(Pictures(bevel, 1), Pictures(bevel, 3));
        Assert.Equal(3 * Pictures(noise, 1), Pictures(noise, 3)); // noise is laid out by the card
    }

    [Fact]
    public void See_through_pixels_beside_an_edge_take_its_colour_so_resizing_a_picture_never_darkens_it()
    {
        // One white pixel in the middle of a row of clear ones.
        var (rgb, alpha) = (new byte[7 * 3], new byte[7]);
        (rgb[9], rgb[10], rgb[11], alpha[3]) = (255, 255, 255, 200);

        PrintObjects.ColourTheEdges(rgb, alpha, 7, 1);

        Assert.Equal([0, 255, 255, 255, 255, 255, 0], Enumerable.Range(0, 7).Select(i => (int)rgb[i * 3]));
        Assert.Equal([0, 0, 0, 200, 0, 0, 0], alpha);
    }

    [Fact]
    public void A_soft_part_too_big_to_draw_at_the_setups_resolution_prints_at_a_lower_one()
    {
        var template = ReferenceCards.OneEffect(BuiltInRecipes.OuterGlow, 75);
        var document = new PrintDocument("Big", Made, null, 2400);
        document.AddCard(CardEvaluator.Evaluate(template, ReferenceCards.Card("Unit", 1))!, _sources);
        using var output = new MemoryStream();
        document.Save(output);

        var sizes = new PdfReader(output.ToArray()).Objects.Values.Where(o => o.Contains("/Subtype /Image", StringComparison.Ordinal))
            .Select(o => (Width: Number(o, "/Width"), Height: Number(o, "/Height"))).ToList();
        Assert.NotEmpty(sizes);
        Assert.All(sizes, s => Assert.InRange(s.Width * s.Height, 1, EffectPictures.MaxPrintPixels * 1.01));
        Assert.Contains(sizes, s => s.Width * s.Height > EffectPictures.MaxPrintPixels * 0.98); // the glow, as big as allowed

        static double Number(string dictionary, string name)
        {
            var at = dictionary.IndexOf(name + " ", StringComparison.Ordinal) + name.Length + 1;
            return double.Parse(dictionary[at..].Split(' ', '/', '>')[0], System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    [Fact]
    public void A_soft_parts_print_resolution_is_the_setups_unless_that_needs_too_many_pixels()
    {
        Assert.Equal(300 / 72.0, EffectPictures.PrintPixelsPerPoint(new RectD(0, 0, 200, 250), 300 / 72.0));
        var big = new RectD(-10, -10, 2000, 3000);
        var scale = EffectPictures.PrintPixelsPerPoint(big, 2400 / 72.0);
        Assert.Equal(EffectPictures.MaxPrintPixels, big.Width * big.Height * scale * scale, 1);
    }

    [Fact]
    public void A_document_with_no_cards_is_refused()
    {
        var document = new PrintDocument("Empty", Made);

        Assert.Throws<InvalidOperationException>(() => document.Save(new MemoryStream()));
    }

    private sealed class Near(double tolerance) : IEqualityComparer<double>
    {
        public bool Equals(double x, double y) => Math.Abs(x - y) <= tolerance;

        public int GetHashCode(double obj) => 0;
    }
}
