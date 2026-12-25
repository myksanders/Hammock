using Hammock.Evaluation;
using Hammock.Model.Printing;
using Hammock.Model.Units;
using Hammock.Print.Imposition;
using Hammock.Rendering.Tests;
using Hammock.Tests.Shared;

namespace Hammock.Print.Tests;

/// <summary>Sheets as Print Setup's preview shows them, and the PDF prints them, compared with approved pictures.</summary>
public sealed class SheetGoldenTests : IDisposable
{
    private const double Dpi = 40;

    private readonly ReferenceCards.Sources _sources = new();

    public void Dispose() => _sources.Dispose();

    private void Check(string name, PrintSetup setup, int cards = 10, int sheet = 0)
    {
        var (front, back) = (CardEvaluator.Evaluate(ReferenceCards.Shapes(), ReferenceCards.Card("Unit", 1)),
            CardEvaluator.Evaluate(ReferenceCards.Variants(), ReferenceCards.Card("Spell", 1)));
        var imposed = Imposer.Impose(setup, [.. Enumerable.Repeat(new ImposedCard(front.Size, front.Bleed, true), cards)]);
        var chosen = imposed.Sheets[sheet];
        using var image = SheetRenderer.Render(chosen, _ => chosen.Side == SheetSide.Front ? front : back, _sources, Dpi);
        GoldenImage.Check(name, image);
    }

    [Fact]
    public void Home_A4_nine_cards_touching_with_crop_marks() => Check("sheet-home-a4", PrintSetup.Starting[1]);

    [Fact]
    public void Home_US_Letter_nine_cards_touching_with_crop_marks() => Check("sheet-home-letter", PrintSetup.Starting[0]);

    [Fact]
    public void Cards_apart_each_with_their_bleed() =>
        Check("sheet-gaps", PrintSetup.Starting[1] with { Spacing = CardSpacing.Gaps, Gutter = Length.Millimetre(6) });

    [Fact]
    public void A_landscape_sheet_of_eight() =>
        Check("sheet-landscape", PrintSetup.Starting[1] with { Orientation = SheetOrientation.Landscape });

    [Fact]
    public void The_backs_of_a_part_filled_sheet_mirrored_for_the_long_edge() =>
        Check("sheet-backs-long-edge", PrintSetup.Starting[1] with { Backs = BackPrinting.LongEdge }, cards: 5, sheet: 1);

    [Fact]
    public void One_card_per_page() => Check("sheet-one-per-page", PrintSetup.Starting[2]);

    [Fact]
    public void A_sideways_card_turned_among_upright_ones()
    {
        var upright = CardEvaluator.Evaluate(ReferenceCards.Shapes(), ReferenceCards.Card("Unit", 1));
        var turned = ReferenceCards.Variants() with { Size = new PhysicalSize(upright.Size.Height, upright.Size.Width) };
        var sideways = CardEvaluator.Evaluate(turned, ReferenceCards.Card("Spell", 1));
        var fronts = new[] { upright, sideways, upright };
        var imposed = Imposer.Impose(PrintSetup.Starting[1], [.. fronts.Select(f => ImposedCard.Of(f, null, upright.Size))]);
        using var image = SheetRenderer.Render(Assert.Single(imposed.Sheets), i => fronts[i], _sources, Dpi);
        GoldenImage.Check("sheet-sideways-card", image);
    }
}
