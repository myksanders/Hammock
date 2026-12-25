using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Model.Printing;
using Hammock.Model.Units;

namespace Hammock.Print.Imposition;

/// <summary>A rectangle on a sheet, from its top left corner.</summary>
public readonly record struct SheetRect(Length X, Length Y, Length Width, Length Height)
{
    public Length Right => X + Width;

    public Length Bottom => Y + Height;

    /// <summary>The rectangle grown by each side's length (shrunk where negative).</summary>
    public SheetRect Grow(Length left, Length top, Length right, Length bottom) =>
        new(X - left, Y - top, Width + left + right, Height + top + bottom);
}

/// <summary>How far a card's bleed shows past its trim on each side: less than all of it where cards meet.</summary>
public readonly record struct BleedEdges(Length Left, Length Top, Length Right, Length Bottom)
{
    public static BleedEdges All(Length bleed) => new(bleed, bleed, bleed, bleed);
}

/// <summary>Which side of the paper a sheet prints.</summary>
public enum SheetSide
{
    Front,
    Back,
}

/// <summary>How a drawing is turned to fit its card's place on the sheet: a sideways one on an upright card (ADR 0054).</summary>
public enum SlotTurn
{
    None,

    /// <summary>A quarter turn clockwise: the drawing's top is at the card's right. Fronts turn this way.</summary>
    Clockwise,

    /// <summary>
    /// A quarter turn anticlockwise: the drawing's top is at the card's left, which is the front's right once the card is
    /// turned over. Backs turn this way, so a card sideways on both sides has the same edge at the top of each.
    /// </summary>
    Anticlockwise,
}

/// <summary>
/// One card on a sheet: which of the job's cards (<see cref="Card"/>, an index into what was imposed), where its trim
/// sits, and how much of its bleed shows around it.
/// </summary>
public sealed record SheetSlot(int Card, SheetRect Trim, BleedEdges Bleed)
{
    /// <summary>The part of the sheet the card prints on: its trim and the bleed that shows.</summary>
    public SheetRect Printed => Trim.Grow(Bleed.Left, Bleed.Top, Bleed.Right, Bleed.Bottom);

    public SlotTurn Turn { get; init; }

    /// <summary>Takes the card's drawing, in points from its own trim corner, to its place on the sheet.</summary>
    public Affine Placement
    {
        get
        {
            var (x, y) = (Trim.X.Points, Trim.Y.Points);
            return Turn switch
            {
                SlotTurn.Clockwise => new Affine(0, 1, -1, 0, x + Trim.Width.Points, y),
                SlotTurn.Anticlockwise => new Affine(0, -1, 1, 0, x, y + Trim.Height.Points),
                _ => Affine.Translation(x, y),
            };
        }
    }
}

/// <summary>A crop mark: a short line from one point to another on the sheet.</summary>
public readonly record struct CropLine(Length X1, Length Y1, Length X2, Length Y2);

/// <summary>
/// A page of the print PDF: its size and side, the cards on it, where they are cut (crop marks, and how thick), and the
/// box around all their trims and bleed that the PDF names as its trim and bleed boxes.
/// </summary>
public sealed record Sheet(PhysicalSize Size, SheetSide Side, int Number, IReadOnlyList<SheetSlot> Slots, IReadOnlyList<CropLine> Marks, Length MarkWeight)
{
    /// <summary>Where the slug's line of text goes (below the cards and their marks), or null when it's off or there's no room.</summary>
    public SheetRect? SlugArea { get; init; }

    /// <summary>The box around every card's trim on the sheet.</summary>
    public SheetRect TrimBox => Around(Slots.Select(s => s.Trim));

    /// <summary>The box around every card's trim and the bleed that shows.</summary>
    public SheetRect BleedBox => Around(Slots.Select(s => s.Printed));

    private SheetRect Around(IEnumerable<SheetRect> rects)
    {
        var list = rects.ToList();
        if (list.Count == 0)
        {
            return new SheetRect(Length.Zero, Length.Zero, Size.Width, Size.Height);
        }

        // Inside the paper, as PDF/X asks of a page's boxes.
        var (left, top) = (Length.Max(Length.Zero, list.Min(r => r.X)), Length.Max(Length.Zero, list.Min(r => r.Y)));
        var (right, bottom) = (Length.Min(Size.Width, list.Max(r => r.Right)), Length.Min(Size.Height, list.Max(r => r.Bottom)));
        return new SheetRect(left, top, right - left, bottom - top);
    }
}

/// <summary>What stands in the way of a setup printing its cards as asked.</summary>
public enum ImpositionProblem
{
    /// <summary>A card doesn't fit inside the paper's margins at all.</summary>
    CardTooBig,

    /// <summary>Fewer cards fit across or down than the setup asks for, so fewer are placed.</summary>
    FewerThanAsked,
}

/// <summary>
/// One card to impose: its trim size, its own bleed, whether it has a back (decision X), and which of its sides are drawn
/// sideways and so are turned to fit the card.
/// </summary>
public readonly record struct ImposedCard(PhysicalSize Size, Length Bleed, bool HasBack, bool FrontTurned = false, bool BackTurned = false)
{
    /// <summary>
    /// The card a front and back make in a set of <paramref name="card"/>-sized cards. A side drawn sideways is turned to the
    /// set's own way up, so sideways cards share sheets with upright ones, and an upright back fits behind a sideways front.
    /// </summary>
    public static ImposedCard Of(DisplayList front, DisplayList? back, PhysicalSize card)
    {
        ArgumentNullException.ThrowIfNull(front);
        var size = IsTurned(front.Size, card) ? card : front.Size;
        return new ImposedCard(size, front.Bleed, back is not null, IsTurned(front.Size, size), back is not null && IsTurned(back.Size, size));
    }

    private static bool IsTurned(PhysicalSize drawn, PhysicalSize card) => drawn != card && drawn == new PhysicalSize(card.Height, card.Width);
}

/// <summary>The sheets a setup makes of a job's cards, and what got in the way.</summary>
public sealed record Imposed(IReadOnlyList<Sheet> Sheets, IReadOnlySet<ImpositionProblem> Problems)
{
    /// <summary>How many cards fit on one sheet, for the first size in the job; 0 when none does.</summary>
    public int PerSheet { get; init; }
}

/// <summary>
/// Lays cards out on sheets from a print setup (Phase 4, step 4): rows and columns centred inside the margins, touching
/// or with gutters (decision Y), crop marks outside the grid at every cut, and a sheet of backs after each sheet of
/// fronts, mirrored for printing on both sides. The PDF and the on-screen preview are both drawn from this.
/// </summary>
public static class Imposer
{
    /// <summary>How tall the slug's line is, and the gap above it.</summary>
    public static readonly Length SlugHeight = Length.Millimetre(3);

    private static readonly Length SlugGap = Length.Millimetre(1);

    /// <summary>The slug's words as a line of small black text filling <paramref name="area"/>, for drawing there.</summary>
    public static DisplayList SlugDrawing(SheetRect area, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var style = TextStyle.Default with { Size = Length.Point(6) };
        var op = TextOp.Of(Transform.Identity, RichText.Of(text), style, area.Width, area.Height, new TextFit(VerticalAlignment.Bottom, ShrinkTo: 0.5));
        return new DisplayList(new PhysicalSize(area.Width, area.Height), Length.Zero, [op]);
    }

    public static Imposed Impose(PrintSetup setup, IReadOnlyList<ImposedCard> cards)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(cards);
        var sheets = new List<Sheet>();
        var problems = new HashSet<ImpositionProblem>();
        var perSheet = -1;
        var withBacks = setup.Backs != BackPrinting.None && cards.Any(c => c.HasBack);
        var number = 0;

        // Cards of one size share sheets; a card of another size starts a new one.
        var start = 0;
        while (start < cards.Count)
        {
            var size = cards[start].Size;
            var end = start;
            while (end < cards.Count && cards[end].Size == size)
            {
                end++;
            }

            var bleed = setup.Bleed ?? cards.Skip(start).Take(end - start).Max(c => c.Bleed);
            var grid = Grid(setup, size, bleed, problems);
            perSheet = perSheet < 0 ? grid.Count : perSheet;
            if (grid.Count == 0)
            {
                break;
            }

            for (var first = start; first < end; first += grid.Count)
            {
                var count = Math.Min(grid.Count, end - first);
                number++;
                var slots = Enumerable.Range(0, count).Select(i => new SheetSlot(first + i, grid.Cells[i], grid.Bleeds[i]) { Turn = cards[first + i].FrontTurned ? SlotTurn.Clockwise : SlotTurn.None }).ToList();
                sheets.Add(new Sheet(grid.Sheet, SheetSide.Front, number, slots, grid.Marks, setup.Marks.Weight) { SlugArea = setup.Slug ? grid.Slug : null });
                if (withBacks)
                {
                    sheets.Add(BackOf(setup, grid, slots, cards, number));
                }
            }

            start = end;
        }

        return new Imposed(sheets, problems) { PerSheet = Math.Max(perSheet, 0) };
    }

    private sealed record Layout(PhysicalSize Sheet, List<SheetRect> Cells, List<BleedEdges> Bleeds, List<CropLine> Marks)
    {
        public SheetRect? Slug { get; init; }

        public int Count => Cells.Count;
    }

    private static Layout Grid(PrintSetup setup, PhysicalSize card, Length bleed, HashSet<ImpositionProblem> problems)
    {
        // A page per card: the card and its bleed, nothing else.
        if (setup.Sheet is not { } sheet)
        {
            var page = new PhysicalSize(card.Width + bleed + bleed, card.Height + bleed + bleed);
            return new Layout(page, [new SheetRect(bleed, bleed, card.Width, card.Height)], [BleedEdges.All(bleed)], []);
        }

        var m = setup.Margins;
        var (areaW, areaH) = (sheet.Width - m.Left - m.Right, sheet.Height - m.Top - m.Bottom);
        var gutter = setup.Spacing == CardSpacing.Gaps ? setup.Gutter : Length.Zero;
        var columns = Fit(areaW, card.Width, gutter);
        var rows = Fit(areaH, card.Height, gutter);
        if (columns == 0 || rows == 0)
        {
            problems.Add(ImpositionProblem.CardTooBig);
            return new Layout(sheet, [], [], []);
        }

        if (setup.Columns is { } c && c > columns || setup.Rows is { } r && r > rows)
        {
            problems.Add(ImpositionProblem.FewerThanAsked);
        }

        columns = Math.Min(columns, setup.Columns ?? columns);
        rows = Math.Min(rows, setup.Rows ?? rows);
        var gridW = (card.Width * columns) + (gutter * (columns - 1));
        var gridH = (card.Height * rows) + (gutter * (rows - 1));
        var left = m.Left + ((areaW - gridW) / 2);
        var top = m.Top + ((areaH - gridH) / 2);

        // Touching cards show their bleed only on the grid's outside; apart, each shows what the gutter leaves room for.
        var between = setup.Spacing == CardSpacing.Gaps ? Length.Min(bleed, gutter / 2) : Length.Zero;
        var cells = new List<SheetRect>();
        var bleeds = new List<BleedEdges>();
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                cells.Add(new SheetRect(left + ((card.Width + gutter) * column), top + ((card.Height + gutter) * row), card.Width, card.Height));
                bleeds.Add(new BleedEdges(
                    column == 0 ? bleed : between,
                    row == 0 ? bleed : between,
                    column == columns - 1 ? bleed : between,
                    row == rows - 1 ? bleed : between));
            }
        }

        var marks = Marks(setup, sheet, cells, bleed, left, top, gridW, gridH);

        // The slug: under the cards, their bleed and their marks, within the paper (not the margins, which are for
        // the cards; a printer that can't print there just leaves it off).
        var below = top + gridH + bleed;
        foreach (var mark in marks)
        {
            below = Length.Max(below, Length.Max(mark.Y1, mark.Y2));
        }

        var slugTop = below + SlugGap;
        var room = slugTop + SlugHeight <= sheet.Height - Length.Millimetre(2);
        return new Layout(sheet, cells, bleeds, marks) { Slug = room ? new SheetRect(left, slugTop, gridW, SlugHeight) : null };
    }

    // How many items of a size fit in a length, with a gap between each.
    private static int Fit(Length space, Length item, Length gap) =>
        space < item ? 0 : 1 + (int)Math.Floor(((space - item).Emu + 0.5) / (item + gap).Emu);

    // Marks outside the grid at every cut, as far from the trim as the offset but never on the bleed (a mark printed on
    // the bleed would show on the card wherever the cut strays), cut short at the paper's edge.
    private static List<CropLine> Marks(PrintSetup setup, PhysicalSize sheet, List<SheetRect> cells, Length bleed, Length left, Length top, Length gridW, Length gridH)
    {
        var marks = new List<CropLine>();
        if (!setup.Marks.Show || setup.Marks.Size <= Length.Zero)
        {
            return marks;
        }

        var (offset, size) = (Length.Max(setup.Marks.Offset, bleed), setup.Marks.Size);
        var (right, bottom) = (left + gridW, top + gridH);
        var xs = cells.SelectMany(c => new[] { c.X, c.Right }).Distinct().Order();
        var ys = cells.SelectMany(c => new[] { c.Y, c.Bottom }).Distinct().Order();
        foreach (var x in xs)
        {
            Add(x, top - offset, x, Length.Max(Length.Zero, top - offset - size));
            Add(x, bottom + offset, x, Length.Min(sheet.Height, bottom + offset + size));
        }

        foreach (var y in ys)
        {
            Add(left - offset, y, Length.Max(Length.Zero, left - offset - size), y);
            Add(right + offset, y, Length.Min(sheet.Width, right + offset + size), y);
        }

        return marks;

        void Add(Length x1, Length y1, Length x2, Length y2)
        {
            // Only what lies on the paper, and only a line with some length left.
            var inside = x1 >= Length.Zero && x1 <= sheet.Width && y1 >= Length.Zero && y1 <= sheet.Height;
            if (inside && (x1 != x2 || y1 != y2))
            {
                marks.Add(new CropLine(x1, y1, x2, y2));
            }
        }
    }

    // The sheet of backs printed behind a sheet of fronts: each card's back where the paper puts it once turned over.
    private static Sheet BackOf(PrintSetup setup, Layout grid, List<SheetSlot> fronts, IReadOnlyList<ImposedCard> cards, int number)
    {
        var sheet = grid.Sheet;
        var portrait = sheet.Height >= sheet.Width;
        var mirrorAcross = setup.Backs switch
        {
            BackPrinting.LongEdge => portrait,
            BackPrinting.ShortEdge => !portrait,
            _ => (bool?)null,
        };
        var slots = new List<SheetSlot>();
        foreach (var front in fronts.Where(f => cards[f.Card].HasBack))
        {
            var (t, b) = (front.Trim, front.Bleed);
            var trim = mirrorAcross switch
            {
                true => t with { X = sheet.Width - t.Right },
                false => t with { Y = sheet.Height - t.Bottom },
                null => t,
            };
            var bleed = mirrorAcross switch
            {
                true => new BleedEdges(b.Right, b.Top, b.Left, b.Bottom),
                false => new BleedEdges(b.Left, b.Bottom, b.Right, b.Top),
                null => b,
            };
            slots.Add(new SheetSlot(front.Card, trim with { X = trim.X + setup.BackOffsetX, Y = trim.Y + setup.BackOffsetY }, bleed)
            {
                Turn = cards[front.Card].BackTurned ? SlotTurn.Anticlockwise : SlotTurn.None,
            });
        }

        // Marks belong on the fronts: the back is cut from the front's side.
        return new Sheet(sheet, SheetSide.Back, number, slots, [], setup.Marks.Weight);
    }
}
