using System.Collections.Immutable;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Printing;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Print.Imposition;

namespace Hammock.Print.Tests;

public sealed class ImpositionTests
{
    private static readonly PhysicalSize Poker = PhysicalSize.Cards.Poker;
    private static readonly Length Bleed = Length.Millimetre(3);

    private static Length Mm(decimal mm) => Length.Millimetre(mm);

    private static ImposedCard[] Cards(int count, bool backs = false, PhysicalSize? size = null) =>
        [.. Enumerable.Repeat(new ImposedCard(size ?? Poker, Bleed, backs), count)];

    private static PrintSetup Home(int n) => PrintSetup.Starting[n - 1];

    private static void Near(Length expected, Length actual) => Assert.True((expected - actual).Abs() < Mm(0.001m), $"Expected {expected}, got {actual}.");

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Home_paper_holds_nine_poker_cards_touching_centred_inside_the_margins(int home)
    {
        var setup = Home(home);
        var imposed = Imposer.Impose(setup, Cards(10));

        Assert.Empty(imposed.Problems);
        Assert.Equal(9, imposed.PerSheet);
        Assert.Equal([9, 1], imposed.Sheets.Select(s => s.Slots.Count));
        Assert.All(imposed.Sheets, s => Assert.Equal(SheetSide.Front, s.Side));
        var sheet = imposed.Sheets[0];
        Assert.Equal(setup.Paper, sheet.Size);

        // Centred: the space left over is shared out evenly on both sides.
        var box = sheet.TrimBox;
        Near(Mm(189), box.Width);
        Near(Mm(264), box.Height);
        Near(sheet.Size.Width - box.Right, box.X);
        Near(sheet.Size.Height - box.Bottom, box.Y);
        Assert.True(box.X >= setup.Margins.Left && box.Y >= setup.Margins.Top);

        // Touching: neighbours share a cut, and bleed shows only around the outside of the grid.
        Near(sheet.Slots[0].Trim.Right, sheet.Slots[1].Trim.X);
        Assert.Equal(new BleedEdges(Bleed, Bleed, Length.Zero, Length.Zero), sheet.Slots[0].Bleed);
        Assert.Equal(BleedEdges.All(Length.Zero), sheet.Slots[4].Bleed);
        Assert.Equal(new BleedEdges(Length.Zero, Length.Zero, Bleed, Bleed), sheet.Slots[8].Bleed);
    }

    [Fact]
    public void Crop_marks_stand_outside_the_grid_and_its_bleed_at_every_cut_and_stay_on_the_paper()
    {
        var sheet = Imposer.Impose(Home(2), Cards(9)).Sheets[0];
        var box = sheet.TrimBox;

        // Three columns and rows: four cuts each way, a mark at both ends of each.
        Assert.Equal(16, sheet.Marks.Count);
        Assert.All(sheet.Marks, m =>
        {
            Assert.True(m.X1 >= Length.Zero && m.X2 <= sheet.Size.Width && m.Y1 >= Length.Zero && m.Y2 <= sheet.Size.Height);
            var outside = m.Y1 < box.Y || m.Y1 > box.Bottom || m.X1 < box.X || m.X1 > box.Right;
            Assert.True(outside, $"A mark at {m} is inside the cards.");
            var bleed = sheet.BleedBox;
            var onBleed = Math.Max(m.X1.Emu, m.X2.Emu) > bleed.X.Emu && Math.Min(m.X1.Emu, m.X2.Emu) < bleed.Right.Emu
                && Math.Max(m.Y1.Emu, m.Y2.Emu) > bleed.Y.Emu && Math.Min(m.Y1.Emu, m.Y2.Emu) < bleed.Bottom.Emu;
            Assert.False(onBleed, $"A mark at {m} is on the bleed.");
        });

        // From the trim by the offset, or past the bleed where the offset is shorter than it (1 mm here, 3 mm of bleed).
        Assert.Contains(sheet.Marks, m => m.X1 == box.X && m.Y1 == box.Y - Bleed);
        var far = Imposer.Impose(Home(2) with { Marks = Home(2).Marks with { Offset = Mm(5) } }, Cards(9)).Sheets[0];
        Assert.Contains(far.Marks, m => m.X1 == box.X && m.Y1 == box.Y - Mm(5));
        Assert.Empty(Imposer.Impose(Home(2) with { Marks = CropMarks.None }, Cards(9)).Sheets[0].Marks);
    }

    [Fact]
    public void The_slug_goes_under_the_cards_and_their_marks_on_fronts_only_and_only_where_there_is_room()
    {
        Assert.Null(Imposer.Impose(Home(2), Cards(9)).Sheets[0].SlugArea);

        var sheets = Imposer.Impose(Home(2) with { Slug = true, Backs = BackPrinting.LongEdge }, Cards(9, backs: true)).Sheets;
        var area = sheets[0].SlugArea!.Value;
        Assert.True(area.Y > sheets[0].Marks.Max(m => Length.Max(m.Y1, m.Y2)));
        Assert.True(area.Bottom <= sheets[0].Size.Height);
        Assert.Equal(sheets[0].TrimBox.X, area.X);
        Assert.Null(sheets[1].SlugArea);

        Assert.Null(Imposer.Impose(Home(3) with { Slug = true }, Cards(1)).Sheets[0].SlugArea); // a page per card: no room
    }

    [Fact]
    public void Cards_apart_show_as_much_bleed_as_half_the_gutter()
    {
        var setup = Home(2) with { Spacing = CardSpacing.Gaps, Gutter = Mm(4) };
        var sheet = Imposer.Impose(setup, Cards(9)).Sheets[0];

        Near(sheet.Slots[0].Trim.Right + Mm(4), sheet.Slots[1].Trim.X);
        Assert.Equal(new BleedEdges(Bleed, Bleed, Mm(2), Mm(2)), sheet.Slots[0].Bleed);
        Assert.Equal(BleedEdges.All(Mm(2)), sheet.Slots[4].Bleed);
        Assert.Equal(BleedEdges.All(Bleed), Imposer.Impose(setup with { Gutter = Mm(8) }, Cards(9)).Sheets[0].Slots[4].Bleed);
    }

    [Fact]
    public void Cards_across_and_down_as_asked_or_as_many_as_fit()
    {
        Assert.Equal(4, Imposer.Impose(Home(2) with { Columns = 2, Rows = 2 }, Cards(9)).PerSheet);

        var tooMany = Imposer.Impose(Home(2) with { Columns = 5 }, Cards(9));
        Assert.Equal(9, tooMany.PerSheet);
        Assert.Contains(ImpositionProblem.FewerThanAsked, tooMany.Problems);

        var landscape = Imposer.Impose(Home(2) with { Orientation = SheetOrientation.Landscape }, Cards(9));
        Assert.Equal(PhysicalSize.Papers.A4.Rotated, landscape.Sheets[0].Size);
        Assert.Equal(8, landscape.PerSheet); // 4 across, 2 down
    }

    [Fact]
    public void A_card_too_big_for_the_paper_makes_no_sheets_and_says_so()
    {
        var imposed = Imposer.Impose(Home(2), Cards(2, size: new PhysicalSize(Mm(250), Mm(300))));

        Assert.Empty(imposed.Sheets);
        Assert.Equal(0, imposed.PerSheet);
        Assert.Contains(ImpositionProblem.CardTooBig, imposed.Problems);
    }

    [Fact]
    public void One_card_per_page_is_each_card_with_its_bleed_and_no_marks()
    {
        var setup = Home(3);
        var sheets = Imposer.Impose(setup, Cards(2)).Sheets;

        Assert.Equal(2, sheets.Count);
        Assert.All(sheets, s =>
        {
            Assert.Equal(new PhysicalSize(Mm(69), Mm(94)), s.Size);
            Assert.Equal(new SheetRect(Bleed, Bleed, Poker.Width, Poker.Height), Assert.Single(s.Slots).Trim);
            Assert.Empty(s.Marks);
        });
        Assert.Equal(new PhysicalSize(Mm(65), Mm(90)), Imposer.Impose(setup with { Bleed = Mm(1) }, Cards(1)).Sheets[0].Size);
    }

    [Fact]
    public void Cards_of_another_size_start_a_new_sheet()
    {
        var mini = new PhysicalSize(Mm(44), Mm(68));
        var sheets = Imposer.Impose(Home(2), [.. Cards(2), .. Cards(3, size: mini), .. Cards(1)]).Sheets;

        Assert.Equal([2, 3, 1], sheets.Select(s => s.Slots.Count));
        Assert.Equal([1, 2, 3], sheets.Select(s => s.Number));
    }

    [Theory]
    [InlineData(BackPrinting.LongEdge, SheetOrientation.Portrait, true)]
    [InlineData(BackPrinting.ShortEdge, SheetOrientation.Portrait, false)]
    [InlineData(BackPrinting.LongEdge, SheetOrientation.Landscape, false)]
    [InlineData(BackPrinting.ShortEdge, SheetOrientation.Landscape, true)]
    public void Backs_follow_each_sheet_of_fronts_mirrored_for_the_way_the_paper_turns(BackPrinting backs, SheetOrientation orientation, bool leftToRight)
    {
        var setup = Home(2) with { Backs = backs, Orientation = orientation, BackOffsetX = Mm(0.5m), BackOffsetY = Mm(-0.25m) };
        var sheets = Imposer.Impose(setup, Cards(3, backs: true)).Sheets;

        Assert.Equal([SheetSide.Front, SheetSide.Back], sheets.Select(s => s.Side));
        var (front, back) = (sheets[0], sheets[1]);
        Assert.Empty(back.Marks);
        var (f, b) = (front.Slots[0], back.Slots[0]);
        Assert.Equal(f.Card, b.Card);
        var mirrored = leftToRight
            ? f.Trim with { X = front.Size.Width - f.Trim.Right }
            : f.Trim with { Y = front.Size.Height - f.Trim.Bottom };
        Near(mirrored.X + Mm(0.5m), b.Trim.X);
        Near(mirrored.Y - Mm(0.25m), b.Trim.Y);
        Assert.Equal(leftToRight ? f.Bleed.Left : f.Bleed.Top, leftToRight ? b.Bleed.Right : b.Bleed.Bottom);
    }

    [Fact]
    public void Backs_on_the_following_page_sit_where_their_fronts_do_and_cards_without_one_leave_a_gap()
    {
        var setup = Home(2) with { Backs = BackPrinting.FollowingPage };
        ImposedCard[] cards = [new(Poker, Bleed, true), new(Poker, Bleed, false), new(Poker, Bleed, true)];

        var sheets = Imposer.Impose(setup, cards).Sheets;

        Assert.Equal([0, 2], sheets[1].Slots.Select(s => s.Card));
        Assert.Equal(sheets[0].Slots[2].Trim, sheets[1].Slots[1].Trim);
        Assert.Single(Imposer.Impose(setup, Cards(2)).Sheets); // no card has a back: no sheet of backs
    }

    [Fact]
    public void A_sideways_front_shares_sheets_with_upright_cards_and_is_turned_to_fit()
    {
        var sideways = new PhysicalSize(Poker.Height, Poker.Width);
        DisplayList Blank(PhysicalSize size) => new(size, Bleed, []);
        var cards = new[]
        {
            ImposedCard.Of(Blank(Poker), Blank(Poker), Poker),
            ImposedCard.Of(Blank(sideways), Blank(Poker), Poker),
            ImposedCard.Of(Blank(sideways), Blank(sideways), Poker),
        };

        var sheets = Imposer.Impose(Home(2) with { Backs = BackPrinting.LongEdge }, cards).Sheets;

        Assert.Equal(2, sheets.Count);
        Assert.Equal([SlotTurn.None, SlotTurn.Clockwise, SlotTurn.Clockwise], sheets[0].Slots.Select(s => s.Turn));
        Assert.Equal([SlotTurn.None, SlotTurn.None, SlotTurn.Anticlockwise], sheets[1].Slots.Select(s => s.Turn));
        Assert.All(sheets.SelectMany(s => s.Slots), s => Assert.Equal((Poker.Width, Poker.Height), (s.Trim.Width, s.Trim.Height)));

        // The drawing's corners land on the slot's, its top at the card's right on the front and left on the back.
        var (front, back) = (sheets[0].Slots[2], sheets[1].Slots[2]);
        var (w, h) = (sideways.Width.Points, sideways.Height.Points);
        Corner(front.Trim.Right, front.Trim.Y, front.Placement.Apply(new PointD(0, 0)));
        Corner(front.Trim.X, front.Trim.Bottom, front.Placement.Apply(new PointD(w, h)));
        Corner(back.Trim.X, back.Trim.Bottom, back.Placement.Apply(new PointD(0, 0)));
        Corner(back.Trim.Right, back.Trim.Y, back.Placement.Apply(new PointD(w, h)));

        static void Corner(Length x, Length y, PointD at)
        {
            Assert.Equal(x.Points, at.X, 6);
            Assert.Equal(y.Points, at.Y, 6);
        }
    }

    [Fact]
    public void A_set_of_sideways_cards_prints_them_as_they_are()
    {
        var sideways = new PhysicalSize(Poker.Height, Poker.Width);
        var card = ImposedCard.Of(new DisplayList(sideways, Bleed, []), null, sideways);

        Assert.Equal(new ImposedCard(sideways, Bleed, false), card);
    }
}

public sealed class PrintJobTests
{
    private static readonly FieldDef Copies = FieldDef.Create("Copies", FieldType.Number);
    private static readonly FieldDef Type = FieldDef.Create("Type", FieldType.Choice, "Unit", "Spell");

    private static (Project Project, CardSet Core, CardSet Promo) Game()
    {
        var project = Project.Create("Game", "Core") with { Schema = new Schema([Copies, Type]) };
        var core = project.Sets[0];
        var promo = CardSet.Create("Promo");
        Card Make(CardSet set, string type, decimal? copies)
        {
            var card = Card.Create(set.Id).With(Type.Id, new ChoiceValue(type));
            return copies is { } c ? card.With(Copies.Id, new NumberValue(c)) : card;
        }

        var cards = new[] { Make(promo, "Unit", 1), Make(core, "Unit", 2), Make(core, "Spell", 0), Make(core, "Unit", null), Make(core, "Unit", 2.9m) };
        return (project with { Sets = [core, promo], Cards = cards.ToImmutableSortedDictionary(c => c.Id, c => c) }, core, promo);
    }

    [Fact]
    public void Every_card_of_every_set_prints_once_in_the_projects_order()
    {
        var (project, core, promo) = Game();

        var cards = PrintJob.Cards(project, new PrintSetup(PrintSetupId.New(), "All"));

        Assert.Equal([core.Id, core.Id, core.Id, core.Id, promo.Id], cards.Select(c => c.Set));
    }

    [Fact]
    public void A_setup_prints_its_sets_the_cards_matching_its_filter_and_copies_from_a_field()
    {
        var (project, core, _) = Game();
        var setup = new PrintSetup(PrintSetupId.New(), "Units")
        {
            Sets = [core.Id],
            Only = Condition.Where(Clause.Is(Type.Id, new ChoiceValue("Unit"))),
            Copies = Copies.Id,
        };

        var cards = PrintJob.Cards(project, setup);

        // 2 copies, an empty copies field prints once, 2.9 prints 2; the spell is filtered out (and asked for 0).
        Assert.Equal(5, cards.Count);
        Assert.All(cards, c => Assert.Equal(new ChoiceValue("Unit"), c.Get(Type.Id)));
        Assert.Equal(0, PrintJob.Copies(project.Cards.Values.Single(c => c.Get(Type.Id) is ChoiceValue { Choice: "Spell" }), Copies.Id));
    }
}
