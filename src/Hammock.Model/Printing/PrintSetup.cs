using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Model.Printing;

/// <summary>Which way up the paper is.</summary>
public enum SheetOrientation
{
    Portrait,
    Landscape,
}

/// <summary>How cards sit beside each other on a sheet (decision Y).</summary>
public enum CardSpacing
{
    /// <summary>Cards touch: one cut separates two cards, and the sheet's margins are widest.</summary>
    Touching,

    /// <summary>Cards stand apart by the gutter, each with as much of its bleed as the gutter leaves room for.</summary>
    Gaps,
}

/// <summary>Whether and how cards' backs print (decision X: a back is its template's back side).</summary>
public enum BackPrinting
{
    /// <summary>Fronts only.</summary>
    None,

    /// <summary>Each sheet of fronts is followed by a sheet of the same cards' backs, in the same places.</summary>
    FollowingPage,

    /// <summary>For double-sided printing flipped on the paper's long edge: backs mirrored left to right.</summary>
    LongEdge,

    /// <summary>For double-sided printing flipped on the paper's short edge: backs mirrored top to bottom.</summary>
    ShortEdge,
}

/// <summary>The space the printer leaves around the page, where no card is placed.</summary>
public readonly record struct PageMargins(Length Top, Length Right, Length Bottom, Length Left)
{
    public static PageMargins All(Length length) => new(length, length, length, length);
}

/// <summary>Short lines outside each card that show where to cut.</summary>
public readonly record struct CropMarks(bool Show, Length Size, Length Offset, Length Weight)
{
    /// <summary>5 mm marks starting 3 mm from the trim (clear of the bleed), a quarter point thick.</summary>
    public static CropMarks Standard { get; } = new(true, Length.Millimetre(5), Length.Millimetre(3), Length.Point(0.25m));

    public static CropMarks None { get; } = Standard with { Show = false };
}

/// <summary>
/// How a project prints (Phase 4, decision U): the paper and how cards sit on it, the marks, backs and colour, and
/// which cards. A project keeps its own setups; Hammock's <see cref="Starting"/> setups can be copied, not changed.
/// </summary>
public sealed record PrintSetup(PrintSetupId Id, string Name)
{
    /// <summary>The paper, portrait; or null for a page per card, each the card's size with its bleed.</summary>
    public PhysicalSize? Paper { get; init; } = PhysicalSize.Papers.A4;

    public SheetOrientation Orientation { get; init; } = SheetOrientation.Portrait;

    public PageMargins Margins { get; init; } = PageMargins.All(Length.Millimetre(5));

    /// <summary>Cards across, or null for as many as fit.</summary>
    public int? Columns { get; init; }

    /// <summary>Cards down, or null for as many as fit.</summary>
    public int? Rows { get; init; }

    public CardSpacing Spacing { get; init; } = CardSpacing.Touching;

    /// <summary>The space between cards when they stand apart (<see cref="CardSpacing.Gaps"/>).</summary>
    public Length Gutter { get; init; } = Length.Millimetre(3);

    /// <summary>How much bleed prints around each card, or null for each template's own.</summary>
    public Length? Bleed { get; init; }

    public CropMarks Marks { get; init; } = CropMarks.Standard;

    public BackPrinting Backs { get; init; } = BackPrinting.None;

    /// <summary>How far to move the backs across, to correct a printer that doesn't line both sides up.</summary>
    public Length BackOffsetX { get; init; }

    /// <summary>How far to move the backs down, to correct a printer that doesn't line both sides up.</summary>
    public Length BackOffsetY { get; init; }

    /// <summary>
    /// The CMYK print profile's file name in the project's profiles folder (decision W, ADR 0040), or null to print in
    /// RGB.
    /// </summary>
    public string? Profile { get; init; }

    /// <summary>The resolution pictures should have at their printed size, in pixels per inch; preflight warns below it.</summary>
    public int PictureResolution { get; init; } = 300;

    /// <summary>
    /// The most ink the print shop allows in one place, all four inks added up in percent; preflight warns above it when
    /// printing in CMYK. Null when nobody needs to be warned.
    /// </summary>
    public int? InkLimit { get; init; } = StandardInkLimit;

    /// <summary>The sets to print, in the project's order; empty for all of them.</summary>
    public ValueList<SetId> Sets { get; init; } = [];

    /// <summary>Only the cards matching this, or every card when it is null.</summary>
    public Condition? Only { get; init; }

    /// <summary>A number field saying how many copies of each card to print, or null for one of each.</summary>
    public FieldId? Copies { get; init; }

    /// <summary>Whether the sheet's slug (outside the cards) names the project, the setup and the date.</summary>
    public bool Slug { get; init; }

    /// <summary>The paper the right way up, or null for a page per card.</summary>
    public PhysicalSize? Sheet => Paper is { } paper
        ? (Orientation == SheetOrientation.Landscape) == paper.IsPortrait ? paper.Rotated : paper
        : null;

    /// <summary>What most shops allow on coated card.</summary>
    public const int StandardInkLimit = 300;

    /// <summary>The lowest ink limit a setup can have: one ink, solid.</summary>
    public const int MinInkLimit = 100;

    /// <summary>The highest ink limit a setup can have: every ink, solid.</summary>
    public const int MaxInkLimit = 400;

    /// <summary>The highest picture resolution a setup can ask for.</summary>
    public const int MaxPictureResolution = 2400;

    /// <summary>The lowest picture resolution a setup can ask for.</summary>
    public const int MinPictureResolution = 72;

    /// <summary>Hammock's own setups, which every project offers (decisions U and V). Copy one to change it.</summary>
    public static IReadOnlyList<PrintSetup> Starting { get; } =
    [
        // Home printers can't print the outer few millimetres; marks are kept short to stay inside the paper.
        new(Fixed(1), "Home US Letter")
        {
            Paper = PhysicalSize.Papers.Letter,
            Margins = PageMargins.All(Length.Millimetre(5)),
            Marks = CropMarks.Standard with { Size = Length.Millimetre(3), Offset = Length.Millimetre(1) },
            PictureResolution = 300,
        },
        new(Fixed(2), "Home A4")
        {
            Paper = PhysicalSize.Papers.A4,
            Margins = PageMargins.All(Length.Millimetre(5)),
            Marks = CropMarks.Standard with { Size = Length.Millimetre(3), Offset = Length.Millimetre(1) },
            PictureResolution = 300,
        },

        // What most print shops ask for: each card alone, with its bleed and no marks (the PDF's boxes say where to cut).
        new(Fixed(3), "One card per page")
        {
            Paper = null,
            Margins = PageMargins.All(Length.Zero),
            Marks = CropMarks.None,
            PictureResolution = 300,
        },
    ];

    /// <summary>Whether this is one of Hammock's <see cref="Starting"/> setups.</summary>
    public bool IsStarting => Starting.Any(s => s.Id == Id);

    /// <summary>A copy to change, with a new identity and name.</summary>
    public PrintSetup Copy(string name) => this with { Id = PrintSetupId.New(), Name = name };

    private static PrintSetupId Fixed(int n) => new(Guid.Parse($"01900000-0000-7000-8000-00000000f0{n:D2}"));
}
