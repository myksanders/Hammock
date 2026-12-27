using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Editing;

namespace Hammock.Services.Design;

/// <summary>The designer's tools (decision J: Illustrator's, with its letters).</summary>
public enum DesignTool
{
    /// <summary>V: select, move, resize and rotate.</summary>
    Select,

    /// <summary>M: drag out a rectangle.</summary>
    Rectangle,

    /// <summary>L: drag out an ellipse.</summary>
    Ellipse,

    /// <summary>F: drag out the frame the card's art appears in.</summary>
    ArtFrame,

    /// <summary>T: drag out a text frame.</summary>
    Text,

    /// <summary>P: click for corners, drag for curves; on a selected path, click a segment to add an anchor or an anchor to delete it.</summary>
    Pen,

    /// <summary>A: pick layers inside groups, and move a path's anchors and handles.</summary>
    DirectSelect,

    /// <summary>G: on a layer filled with a gradient, drag its ends, colours and midpoints; drag across a shape for a new one.</summary>
    Gradient,

    /// <summary>+: click a line of a path or shape to put a point on it.</summary>
    AddAnchor,

    /// <summary>−: click a point to remove it, joining its neighbours.</summary>
    DeleteAnchor,

    /// <summary>Shift+C (Illustrator's Anchor Point): click a point for a corner, drag one for handles, drag a line to bend it.</summary>
    AnchorPoint,

    /// <summary>C: click a line or point to cut the path there.</summary>
    Scissors,
}

public static class DesignTools
{
    /// <summary>Whether a tool shows and edits the points of the selected paths and shapes.</summary>
    public static bool EditsPoints(this DesignTool tool) =>
        tool is DesignTool.DirectSelect || tool.IsPenGroup();

    /// <summary>The tools kept together under the pen.</summary>
    public static bool IsPenGroup(this DesignTool tool) =>
        tool is DesignTool.Pen or DesignTool.AddAnchor or DesignTool.DeleteAnchor or DesignTool.AnchorPoint or DesignTool.Scissors;
}

/// <summary>What a click of the pen would do where the pointer is: the pointer shows it, as Illustrator's.</summary>
public enum PenAction
{
    /// <summary>Start a new path.</summary>
    Start,

    /// <summary>Add a point to the path being drawn.</summary>
    AddPoint,

    /// <summary>Close the path being drawn on its first point.</summary>
    Close,

    /// <summary>The last point again: drop its handle ahead.</summary>
    DropHandle,

    /// <summary>Join the path being drawn to another open path's end.</summary>
    Join,

    /// <summary>Carry an open path on from its end.</summary>
    Continue,

    /// <summary>Ctrl+click away: end the path being drawn, open.</summary>
    End,

    /// <summary>Ctrl held with no path being drawn: direct selection, for this press.</summary>
    DirectSelect,

    /// <summary>Alt on a point of the selected path: make it a corner, or pull out handles.</summary>
    Convert,

    /// <summary>A point of the selected path: delete it.</summary>
    DeleteAnchor,

    /// <summary>A line of the selected path: add a point on it.</summary>
    AddAnchor,

    /// <summary>Ctrl while drawing, on a point, handle or line of the path in hand: move it, and carry on drawing.</summary>
    Adjust,

    /// <summary>Alt on a line: drag to bend it.</summary>
    Bend,

    /// <summary>Alt on a handle: move it alone.</summary>
    MoveHandle,

    /// <summary>The Scissors on a line or point: cut the path there.</summary>
    Cut,

    /// <summary>One of the tools under the pen, away from anything it works on.</summary>
    None,
}

/// <summary>Why a text frame can't be outlined.</summary>
public enum OutlineRefusal
{
    /// <summary>It isn't a text frame.</summary>
    NotText,

    /// <summary>Its words include card data, so they change from card to card.</summary>
    ShowsData,

    /// <summary>Its colour comes from card data (a link or a rule).</summary>
    ColourFromData,
}

/// <summary>Keys held during a drag. Shift constrains (straight lines, squares, 15° turns); Alt works from the centre.</summary>
[Flags]
public enum DragKeys
{
    None = 0,
    Shift = 1,
    Alt = 2,

    /// <summary>Ctrl (Cmd on a Mac).</summary>
    Ctrl = 4,

    /// <summary>The space bar, held during a drag: the pen moves the point it is placing.</summary>
    Space = 8,
}

/// <summary>A part of the selection frame the pointer can grab.</summary>
public enum Grip
{
    None,
    Body,
    Top,
    TopRight,
    Right,
    BottomRight,
    Bottom,
    BottomLeft,
    Left,
    TopLeft,
    Rotate,
}

/// <summary>The names new layers get; the app supplies them in the user's language.</summary>
/// <remarks>A new text frame is named <see cref="Text"/> and starts with it as its words, so it shows on the card.</remarks>
public sealed record LayerNames(string Rectangle, string Ellipse, string ArtFrame, string Group, string Path, string ClipGroup, string Text);

/// <summary>
/// The frame drawn around the selection, on the card: its corners clockwise from the top-left (turned with a
/// single turned layer), and whether its side and corner grips resize.
/// </summary>
public sealed record SelectionFrame(IReadOnlyList<PointD> Corners, bool CanResize)
{
    public PointD Centre => new((Corners[0].X + Corners[2].X) / 2, (Corners[0].Y + Corners[2].Y) / 2);

    /// <summary>Where each resize grip sits, clockwise from the top edge's middle.</summary>
    public IEnumerable<(Grip Grip, PointD At)> Grips()
    {
        PointD Mid(int a, int b) => new((Corners[a].X + Corners[b].X) / 2, (Corners[a].Y + Corners[b].Y) / 2);
        yield return (Grip.Top, Mid(0, 1));
        yield return (Grip.TopRight, Corners[1]);
        yield return (Grip.Right, Mid(1, 2));
        yield return (Grip.BottomRight, Corners[2]);
        yield return (Grip.Bottom, Mid(2, 3));
        yield return (Grip.BottomLeft, Corners[3]);
        yield return (Grip.Left, Mid(3, 0));
        yield return (Grip.TopLeft, Corners[0]);
    }
}

/// <summary>
/// One template open in the designer: the selection and the active tool, and what a press, drag and release
/// on the canvas do. Points are on the card, in points; <c>reach</c> is how far from a grip still grabs it,
/// in points at the current zoom. Every change goes through <see cref="TemplateCommands"/>, so it is undoable;
/// a whole drag is one undo step.
/// </summary>
/// <summary>
/// The preview card's art, as far as the designer needs it to move the art inside its frames: the card, and the
/// art's size in pixels and resolution (read from the file by the app).
/// </summary>
public sealed record PreviewArt(CardId Card, double PixelWidth, double PixelHeight, double PixelsPerInch);

public sealed partial class DesignSession
{
    private readonly TemplateCommands _commands;
    private readonly LayerNames _names;
    private List<LayerId> _selection = [];
    private Drag? _drag;
    private DesignTool _tool;
    private List<Anchor>? _pen;
    private LayerId? _isolated;
    private int? _penDragging;
    private bool _penClosing;

    // While the pen drags out a point's handles: where the pointer was last, whether only the outgoing handle moves
    // (after Alt, or when dragging again from the last point), as Illustrator's pen.
    private PointD _penLast;
    private bool _penOutOnly;
    private bool _penMoved;
    private IReadOnlyList<AnchorRef> _anchors = [];
    private IReadOnlyList<SegmentRef> _lines = [];

    // The path being drawn as it was before each point or change, and what undoing has taken back.
    private readonly List<IReadOnlyList<Anchor>> _penPast = [];
    private readonly List<IReadOnlyList<Anchor>> _penFuture = [];

    // Ctrl while drawing: the point, handle or line of the path in hand being moved.
    private PenAdjustment? _penAdjusting;
    private int? _penPicked;
    private Anchor? _penLeadsTo;

    // The tool a Ctrl-press put aside for direct selection, until the pointer is let go.
    private DesignTool? _momentaryFrom;

    // The open path the pen is carrying on, when it started from one of its ends: the pen's anchors began as that
    // figure's, turned so the end clicked comes last.
    private OpenEnd? _penContinues;

    public DesignSession(TemplateCommands commands, TemplateId template, LayerNames names)
    {
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        _names = names ?? throw new ArgumentNullException(nameof(names));
        TemplateId = template;
    }

    /// <summary>Raised when the selection, the marquee or the snap guides change.</summary>
    public event EventHandler? Changed;

    public TemplateId TemplateId { get; }

    public Template Template => _commands.Get(TemplateId);

    /// <summary>The tool in use. Leaving the pen finishes the path it was drawing.</summary>
    public DesignTool Tool
    {
        get => _tool;
        set
        {
            if (_tool == DesignTool.Pen && value != DesignTool.Pen)
            {
                FinishPen();
            }

            // The tools that edit points share what is picked, so going between them keeps it.
            if (!_tool.EditsPoints() || !value.EditsPoints())
            {
                SelectedAnchor = null;
            }

            _tool = value;
            OnChanged();
        }
    }

    /// <summary>
    /// The art the Direct Selection tool moves when it drags inside an art frame (as in InDesign), kept with the card,
    /// not the template; null when the preview card has no art to move.
    /// </summary>
    public PreviewArt? Art { get; set; }

    /// <summary>
    /// Where the art sits in <paramref name="frame"/> for the preview card now, as a placement by hand: the card's own
    /// when it has one, otherwise what the frame's fill or fit works out to. Null without <see cref="Art"/>.
    /// </summary>
    public ArtCrop? CurrentCrop(ArtFrameLayer frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (Art is not { } art || _commands.Document.Current.Cards.GetValueOrDefault(art.Card) is not { } card)
        {
            return null;
        }

        if (card.Art?.Crop is { } crop)
        {
            return crop;
        }

        var placed = PicturePlacement.Place(art.PixelWidth, art.PixelHeight, art.PixelsPerInch, frame.Width.Points, frame.Height.Points, frame.Fit, frame.Offset, frame.Scale);
        var (offset, scale) = PicturePlacement.AsManual(art.PixelWidth, art.PixelsPerInch, placed);
        return new ArtCrop(offset, scale);
    }

    /// <summary>The anchors of the path the pen is drawing, on the card; null when it isn't drawing one.</summary>
    public IReadOnlyList<Anchor>? PenAnchors => _pen;

    /// <summary>Where the pointer is while the pen draws, for the line to the next anchor.</summary>
    public PointD? PenHover { get; private set; }

    /// <summary>
    /// The piece a click would add to the path being drawn, for the canvas to show before the click: from its last point, with
    /// that point's handle, to where the pointer is (or to the point it would close or join onto, with its handle).
    /// </summary>
    public (Anchor From, Anchor To)? PenPreview =>
        _pen is [.., var last] && _penDragging is null && PenHover is { } hover ? (last, _penLeadsTo ?? Anchor.Corner(hover)) : null;

    /// <summary>
    /// The handles on show of the path being drawn: the last point's, the one before it that shapes the last piece, and those of a
    /// point moved with Ctrl. Ctrl can move any of them. (Their layer is empty: the path isn't in one yet.)
    /// </summary>
    public IReadOnlyList<PathHandle> PenHandles
    {
        get
        {
            var shown = new List<PathHandle>();
            if (_pen is { } pen)
            {
                Add(pen.Count - 1, AnchorPart.In);
                Add(pen.Count - 1, AnchorPart.Out);
                Add(pen.Count - 2, AnchorPart.Out);
                if (_penPicked is { } picked)
                {
                    Add(picked, AnchorPart.In);
                    Add(picked, AnchorPart.Out);
                }
            }

            return shown;

            void Add(int index, AnchorPart part)
            {
                if (index < 0 || index >= _pen!.Count)
                {
                    return;
                }

                var a = _pen[index];
                var at = part == AnchorPart.In ? a.In : a.Out;
                if (at != a.At && !shown.Any(h => h.Anchor.Index == index && h.Part == part))
                {
                    shown.Add(new PathHandle(new AnchorRef(default, 0, index), part, a.At, at));
                }
            }
        }
    }

    /// <summary>Whether the pen has a point it took back to put on again (<see cref="RedoPen"/>).</summary>
    public bool CanRedoPen => _pen is not null && _penFuture.Count > 0;

    /// <summary>
    /// Undo while the pen draws takes back its last step (a point, or a change to one), and with nothing left, the path.
    /// False when it isn't drawing, so undo is the project's.
    /// </summary>
    public bool UndoPen()
    {
        if (_pen is not { } pen)
        {
            return false;
        }

        if (_penPast is [.., var before])
        {
            _penFuture.Add([.. pen]);
            _penPast.RemoveAt(_penPast.Count - 1);
            ShowPen(before);
        }
        else
        {
            AbandonPen();
        }

        return true;
    }

    /// <summary>Puts back the pen's step that <see cref="UndoPen"/> took last. False when the pen isn't drawing.</summary>
    public bool RedoPen()
    {
        if (_pen is not { } pen)
        {
            return false;
        }

        if (_penFuture is [.., var after])
        {
            _penPast.Add([.. pen]);
            _penFuture.RemoveAt(_penFuture.Count - 1);
            ShowPen(after);
        }

        return true;
    }

    private void ShowPen(IReadOnlyList<Anchor> anchors)
    {
        _pen = [.. anchors];
        (_penDragging, _penClosing, _penAdjusting, _penPicked, PenHover, Guides) = (null, false, null, null, null, null);
        OnChanged();
    }

    // Drops the path being drawn; one that was carrying a path on leaves that path as it was.
    private void AbandonPen()
    {
        var from = _penContinues?.Layer;
        ClearPen();
        if (from is { } layer)
        {
            _selection = [layer];
        }

        OnChanged();
    }

    private void ClearPen()
    {
        (_pen, _penDragging, _penClosing, PenHover, _penContinues, _penAdjusting, _penPicked, _penLeadsTo, _penMirror, Guides) = (null, null, false, null, null, null, null, null, null, null);
        _penPast.Clear();
        _penFuture.Clear();
    }

    // Before a step of the pen: what undoing it goes back to.
    private void RecordPen()
    {
        _penPast.Add([.. _pen!]);
        _penFuture.Clear();
    }

    /// <summary>The anchor the direct selection tool last picked, while its path stays selected.</summary>
    public AnchorRef? SelectedAnchor
    {
        get => SelectedAnchors is [.., var last] ? last : null;
        private set => (_anchors, _lines) = (value is { } anchor ? [anchor] : [], []);
    }

    /// <summary>
    /// The anchors the direct selection tool has picked (Shift-click, or a box around them), last picked last; arrows
    /// nudge them, Delete deletes them and a drag moves them together. Only those of selected paths that still exist.
    /// </summary>
    public IReadOnlyList<AnchorRef> SelectedAnchors
    {
        get
        {
            var template = Template;
            return [.. _anchors.Where(a => _selection.Contains(a.Layer) && PathEdits.AnchorsOf(template.FindLayer(a.Layer)) is { } figures
                && a.Figure < figures.Count && a.Index < figures[a.Figure].Anchors.Count)];
        }
    }

    /// <summary>
    /// The lines and curves between points that direct selection has picked (a click on one): the arrows and a drag move their
    /// ends, and Delete deletes them.
    /// </summary>
    public IReadOnlyList<SegmentRef> SelectedLines
    {
        get
        {
            var template = Template;
            return [.. _lines.Where(l => _selection.Contains(l.Layer) && PathEdits.AnchorsOf(template.FindLayer(l.Layer)) is { } figures
                && l.Figure < figures.Count && l.Index < figures[l.Figure].Anchors.Count - (figures[l.Figure].Closed ? 0 : 1))];
        }
    }

    // The picked anchors and the ends of the picked lines: what a drag or the arrows move.
    private List<AnchorRef> PickedAnchors()
    {
        var template = Template;
        return [.. SelectedAnchors.Concat(SelectedLines.SelectMany(l => new[]
        {
            new AnchorRef(l.Layer, l.Figure, l.Index),
            new AnchorRef(l.Layer, l.Figure, (l.Index + 1) % PathEdits.AnchorsOf(template.FindLayer(l.Layer))![l.Figure].Anchors.Count),
        })).Distinct()];
    }

    /// <summary>
    /// The handles on show, on the card: both of each picked anchor, and the neighbours' that shape the same pieces of the
    /// path, as Illustrator shows them. Direct selection can take any of them.
    /// </summary>
    public IReadOnlyList<PathHandle> ShownHandles
    {
        get
        {
            var picked = SelectedAnchors;
            var lines = SelectedLines;
            if (picked.Count == 0 && lines.Count == 0)
            {
                return [];
            }

            var paths = EditablePaths.ToDictionary(p => p.Layer, p => p.Figures);
            var shown = new List<PathHandle>();
            foreach (var anchor in picked.Reverse().Where(a => paths.ContainsKey(a.Layer)))
            {
                Add(anchor, AnchorPart.In);
                Add(anchor, AnchorPart.Out);
            }

            foreach (var anchor in picked.Where(a => paths.ContainsKey(a.Layer)))
            {
                var figure = paths[anchor.Layer][anchor.Figure];
                var count = figure.Anchors.Count;
                if (figure.Closed || anchor.Index > 0)
                {
                    Add(anchor with { Index = (anchor.Index + count - 1) % count }, AnchorPart.Out);
                }

                if (figure.Closed || anchor.Index < count - 1)
                {
                    Add(anchor with { Index = (anchor.Index + 1) % count }, AnchorPart.In);
                }
            }

            foreach (var line in lines.Where(l => paths.ContainsKey(l.Layer)))
            {
                var count = paths[line.Layer][line.Figure].Anchors.Count;
                Add(new AnchorRef(line.Layer, line.Figure, line.Index), AnchorPart.Out);
                Add(new AnchorRef(line.Layer, line.Figure, (line.Index + 1) % count), AnchorPart.In);
            }

            return shown;

            void Add(AnchorRef anchor, AnchorPart part)
            {
                var a = paths[anchor.Layer][anchor.Figure].Anchors[anchor.Index];
                var at = part == AnchorPart.In ? a.In : a.Out;
                if (at != a.At && !shown.Any(h => h.Anchor == anchor && h.Part == part))
                {
                    shown.Add(new PathHandle(anchor, part, a.At, at));
                }
            }
        }
    }

    /// <summary>
    /// The group or layer being worked inside (isolation mode), as Illustrator's double-click: clicks, marquees and
    /// Select All pick only inside it, new layers go into it, and the canvas fades the rest. Null when not isolated, or
    /// once it has been deleted, hidden or locked.
    /// </summary>
    public LayerId? Isolated => _isolated is { } id && Reachable(id) ? id : null;

    /// <summary>Where isolation mode is, from the top: the layers around <see cref="Isolated"/>, then it. Empty when not isolated.</summary>
    public IReadOnlyList<Layer> IsolationPath
    {
        get
        {
            if (Isolated is not { } id)
            {
                return [];
            }

            var template = Template;
            var path = new List<Layer>();
            for (var layer = template.FindLayer(id); layer is not null; layer = template.ParentOf(layer.Id))
            {
                path.Insert(0, layer);
            }

            return path;
        }
    }

    /// <summary>The group new layers go into: the isolated group, or the group around an isolated layer.</summary>
    private LayerId? InsertionParent => Isolated is not { } id ? null
        : Template.FindLayer(id) is GroupLayer ? id
        : Template.ParentOf(id)?.Id;

    /// <summary>
    /// Works inside <paramref name="layer"/>: a group or folder, or a single shape, path or picture, shown alone and
    /// selected (Illustrator's isolation mode). Text frames aren't isolated: a double-click on one types in it. False
    /// when it can't be (hidden, locked, or text).
    /// </summary>
    public bool Isolate(LayerId layer)
    {
        if (Template.FindLayer(layer) is not { } found || found is TextLayer || !Reachable(layer))
        {
            return false;
        }

        Cancel();
        FinishPen();
        _isolated = layer;
        _selection = found is GroupLayer ? [] : [layer];
        SelectedAnchor = null;
        OnChanged();
        return true;
    }

    /// <summary>Steps out of isolation by one level, to the group around, selecting what was isolated (Esc).</summary>
    public void StepOut()
    {
        if (Isolated is not { } id)
        {
            return;
        }

        _isolated = Template.ParentOf(id)?.Id;
        _selection = [id];
        SelectedAnchor = null;
        OnChanged();
    }

    /// <summary>Leaves isolation altogether, selecting the outermost group it was in, as a click would pick it.</summary>
    public void LeaveIsolation()
    {
        if (_isolated is null)
        {
            return;
        }

        var outermost = IsolationPath.FirstOrDefault(l => l is not GroupLayer { IsFolder: true });
        _isolated = null;
        _selection = outermost is null ? [] : [outermost.Id];
        SelectedAnchor = null;
        OnChanged();
    }

    // Whether a layer and every group around it are shown and unlocked, so it can be worked in.
    private bool Reachable(LayerId id)
    {
        var template = Template;
        for (var layer = template.FindLayer(id); layer is not null; layer = template.ParentOf(layer.Id))
        {
            if (!layer.Visible || layer.Locked)
            {
                return false;
            }
        }

        return template.FindLayer(id) is not null;
    }

    // Whether a layer lies inside what is isolated (or is it).
    private bool InsideIsolation(LayerId id)
    {
        if (Isolated is not { } isolated)
        {
            return true;
        }

        var template = Template;
        for (var layer = template.FindLayer(id); layer is not null; layer = template.ParentOf(layer.Id))
        {
            if (layer.Id == isolated)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The anchors of the selected paths, rectangles and ellipses, on the card and topmost first, while a tool that edits points
    /// is in use; the canvas shows them. A rectangle's or ellipse's are those of the path that editing one makes it.
    /// </summary>
    public IReadOnlyList<(LayerId Layer, IReadOnlyList<AnchorFigure> Figures)> EditablePaths
    {
        get
        {
            if (!Tool.EditsPoints())
            {
                return [];
            }

            var template = Template;
            var selection = Selection;
            return
            [
                .. selection.OrderByDescending(id => selection.Count == 1 ? 0 : Order(template, id))
                    .Where(id => template.FindLayer(id) is { Locked: false })
                    .Select(id => (id, OnCard(template, id)!))
                    .Where(p => p.Item2 is not null),
            ];
        }
    }

    // A path's or shape's figures where they are on the card, or null for any other layer.
    private static IReadOnlyList<AnchorFigure>? OnCard(Template template, LayerId id)
    {
        if (PathEdits.AnchorsOf(template.FindLayer(id)) is not { } figures)
        {
            return null;
        }

        var toCard = LayerGeometry.ToCard(template, id);
        return [.. figures.Select(f => f with { Anchors = [.. f.Anchors.Select(a => a.Map(toCard.Apply))] })];
    }

    /// <summary>Whether a selected layer, or one in a selected group, is a rectangle or ellipse that could become a path.</summary>
    public bool CanConvertToPath => LiveShapeIds(Selection).Any();

    /// <summary>
    /// Turns the selected rectangles and ellipses, and those in selected groups, into paths that look the same, as one
    /// undo step (Object → Convert to Path). Their points can then be moved; their size and corners no longer edit as numbers.
    /// </summary>
    public void ConvertToPath() => ConvertToPath(Selection);

    /// <summary>Turns the rectangles and ellipses among <paramref name="layers"/> (and inside them) into paths.</summary>
    public void ConvertToPath(IEnumerable<LayerId> layers)
    {
        var ids = LiveShapeIds(layers).ToList();
        if (ids.Count == 0)
        {
            return;
        }

        Act(EditLabels.ConvertToPath, t => ids.Aggregate(t, (template, id) => template.UpdateLayer(id, l => PathEdits.ToPathLayer(l) ?? l)));
    }

    /// <summary>
    /// Why a text frame can't be outlined from the template alone, or null when it can: its words or its colour come
    /// from card data, so they change from card to card (Type → Create Outlines).
    /// </summary>
    public static OutlineRefusal? CannotOutline(Template template, LayerId layer)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (template.FindLayer(layer) is not TextLayer text)
        {
            return OutlineRefusal.NotText;
        }

        if (text.Parts.Any(p => p is FieldText))
        {
            return OutlineRefusal.ShowsData;
        }

        var colourFromData = template.Bindings.Any(b => b.Layer == layer && (b.Property == BoundProperty.TextColour || (b.Property == BoundProperty.StrokeColour && text.Stroke is not null)))
            || template.Rules.Any(r => r.Changes.Any(c => c.Layer == layer && (c is SetTextColour || (c is SetStrokePaint && text.Stroke is not null))));
        return colourFromData ? OutlineRefusal.ColourFromData : null;
    }

    /// <summary>
    /// Type → Create Outlines: each text frame in <paramref name="outlines"/> becomes a group of paths, one per colour,
    /// filled as its words were (the glyph outlines the app laid them out into, in the frame's own space). The group
    /// keeps the frame's id, name, place and opacity, so its show conditions and opacity links carry on. One undo step.
    /// </summary>
    public void CreateOutlines(IReadOnlyDictionary<LayerId, IReadOnlyList<InkedOutline>> outlines)
    {
        ArgumentNullException.ThrowIfNull(outlines);
        if (outlines.Count == 0)
        {
            return;
        }

        Act(EditLabels.CreateOutlines, t => outlines.Aggregate(t, (template, frame) => template.UpdateLayer(frame.Key, l =>
        {
            var text = (TextLayer)l;
            ValueList<Layer> paths =
            [
                // The line around the letters stays behind them, a path of its own.
                .. new LaidOutText([.. frame.Value], 1, false, false).Outlined(text.Stroke) is { Outline: PathOutline around } line
                    ? new[] { (Layer)PathLayer.Create(_names.Path, around.Path, null, line.Stroke) }
                    : [],
                .. frame.Value
                    .GroupBy(p => (p.Colour, p.Outline.FillRule))
                    .Select(g => (Layer)PathLayer.Create(_names.Path, new PathGeometry([.. g.SelectMany(p => p.Outline.Figures)], g.Key.FillRule), new SolidPaint(g.Key.Colour))),
            ];
            return new GroupLayer(text.Id, text.Name, text.Transform, text.Opacity, text.Visible, text.Locked, paths) { Blend = text.Blend, Finish = text.Finish, LetsFinishesThrough = text.LetsFinishesThrough };
        })));
    }

    private IEnumerable<LayerId> LiveShapeIds(IEnumerable<LayerId> layers)
    {
        var template = Template;
        return TemplateEdits.Shapes(template, [.. layers]).Where(id => template.FindLayer(id) is (RectangleLayer or EllipseLayer) and { Locked: false });
    }

    /// <summary>The selected layers that still exist, in the order they were selected.</summary>
    public IReadOnlyList<LayerId> Selection => [.. _selection.Where(id => Template.FindLayer(id) is not null)];

    /// <summary>The rectangle being dragged out to select, while there is one.</summary>
    public RectD? Marquee { get; private set; }

    /// <summary>The guide lines the moving selection has snapped to, while dragging.</summary>
    public Snap? Guides { get; private set; }

    public bool IsDragging => _drag is not null || _penDragging is not null || _penAdjusting is not null;

    /// <summary>
    /// The frame around the selection, or null with nothing selected. Only the selection tool resizes: with the pen
    /// or direct selection the frame shows what is selected but has no grips.
    /// </summary>
    public SelectionFrame? Frame
    {
        get
        {
            var selection = Selection;
            if (selection.Count == 0)
            {
                return null;
            }

            var template = Template;
            if (selection.Count == 1)
            {
                return new SelectionFrame(LayerGeometry.Corners(template, selection[0]), CanResize: !Tool.EditsPoints());
            }

            var box = selection.Select(id => LayerGeometry.CardBounds(template, id)).Aggregate((a, b) => a.Union(b));
            return new SelectionFrame([new(box.X, box.Y), new(box.Right, box.Y), new(box.Right, box.Bottom), new(box.X, box.Bottom)], CanResize: false);
        }
    }

    public void Select(IEnumerable<LayerId> layers)
    {
        _selection = [.. layers.Distinct()];

        // Choosing a layer outside (in the layers panel) leaves isolation, as in Illustrator.
        if (!_selection.All(InsideIsolation))
        {
            _isolated = null;
        }

        _anchors = [.. _anchors.Where(a => _selection.Contains(a.Layer))];
        _lines = [.. _lines.Where(l => _selection.Contains(l.Layer))];

        OnChanged();
    }

    public void SelectAll() => Select(LayerGeometry.Pickable(Template, Isolated).Select(l => l.Id));

    /// <summary>What the pointer would grab at <paramref name="point"/>: a grip, the selection's body, or nothing.</summary>
    public Grip GripAt(PointD point, double reach)
    {
        if (Frame is not { } frame)
        {
            return Grip.None;
        }

        if (frame.CanResize)
        {
            foreach (var (grip, at) in frame.Grips())
            {
                if (Distance(point, at) <= reach)
                {
                    return grip;
                }
            }
        }

        if (Inside(frame, point))
        {
            return Grip.Body;
        }

        // Just outside a corner turns the selection, as in Illustrator.
        return frame.Corners.Any(c => Distance(point, c) <= reach * 4) ? Grip.Rotate : Grip.None;
    }

    /// <summary>
    /// Smart selection (decision T): the selected layers when they are evenly spaced in a row or column, with the selection
    /// tool. The canvas puts a handle in each gap and a dot on each layer.
    /// </summary>
    public Spread? Spread => Tool == DesignTool.Select && _pen is null && (_drag is null || _drag.Kind is DragKind.Spacing or DragKind.Swap or DragKind.Move)
        ? Spread.Find(Template, Selection)
        : null;

    /// <summary>Sets every gap of the evenly spaced selection at once (the Spacing box), the first layer staying put.</summary>
    public void SetSpacing(double points)
    {
        if (Spread is { } spread)
        {
            _commands.Apply(EditLabels.Respace, TemplateId, t => spread.Respace(t, points));
            OnChanged();
        }
    }

    // A press on a spread's gap handle respaces it; on a layer's dot, takes the layer to another place in the order.
    private bool PressSpread(PointD point, double reach)
    {
        if (Spread is not { } spread)
        {
            return false;
        }

        var near = reach * 2;
        if (spread.GapHandles.Any(h => Distance(h, point) <= near))
        {
            _drag = new Drag(DragKind.Spacing, point, Template, Begin(EditLabels.Respace), Grip.None) { Spread = spread };
            return true;
        }

        var dot = spread.Boxes.ToList().FindIndex(b => Distance(b.Centre, point) <= near);
        if (dot >= 0)
        {
            _drag = new Drag(DragKind.Swap, point, Template, Begin(EditLabels.Reorder), Grip.None) { Spread = spread, SwapFrom = dot };
            return true;
        }

        return false;
    }

    private void DragSpread(Drag drag, PointD point)
    {
        var spread = drag.Spread!;
        if (drag.Kind == DragKind.Spacing)
        {
            // Every gap grows or shrinks with the drag, to the nearest tenth of a millimetre, as guides land.
            var along = spread.Axis == SpreadAxis.Across ? point.X - drag.From.X : point.Y - drag.From.Y;
            var gap = GuidePlace(Math.Max(0, spread.Gap + along)).Points;
            drag.Change!.Show(t => spread.Respace(t, gap));
        }
        else
        {
            var to = spread.SlotAt(point, drag.SwapFrom);
            drag.Change!.Show(t => spread.Reorder(t, drag.SwapFrom, to));
        }

        Guides = Spread is { } now ? new Snap(0, 0, null, null) { Measures = now.Gaps } : null;
        OnChanged();
    }

    /// <summary>
    /// With the Gradient tool, the handles of the selected shape's gradient fill: one shape, filled with a gradient. As in
    /// Illustrator, they show only for one shape at a time.
    /// </summary>
    public GradientHandles? Gradient =>
        Tool == DesignTool.Gradient && _selection.Count == 1
            ? GradientHandles.Of(Template, _selection[0])
            : null;

    /// <summary>A colour as it shows, swatches looked up (the canvas paints the gradient's colours on its handles).</summary>
    public Colour Resolve(Colour colour) => _commands.Document.Current.Resolve(colour);

    // The Gradient tool: a press on a part of the selected shape's gradient takes it; anywhere else on a shape selects it
    // and a drag from there draws its gradient anew, as Illustrator's.
    private void PressGradient(PointD point, double reach)
    {
        if (Gradient is { } gradient && gradient.PartAt(point, reach * 1.5) is { } part)
        {
            _drag = new Drag(DragKind.GradientPart, point, Template, Begin(EditLabels.EditGradient), Grip.None)
            {
                Gradient = gradient,
                GradientPart = part.Part,
                GradientIndex = part.Index,
            };
            return;
        }

        if (LayerGeometry.HitTest(Template, point, Isolated) is not { } hit || Template.FindLayer(hit) is not ShapeLayer)
        {
            Select([]);
            return;
        }

        Select([hit]);
        _drag = new Drag(DragKind.GradientDraw, point, Template, Begin(EditLabels.EditGradient), Grip.None);
    }

    // Shift keeps the line to 45° steps, as Illustrator's; a colour dragged well off the line, with more than two, is
    // taken off it, as in Illustrator's gradient slider.
    private void DragGradient(Drag drag, PointD point, DragKeys keys, double reach)
    {
        var shift = keys.HasFlag(DragKeys.Shift);
        if (drag.Kind == DragKind.GradientDraw)
        {
            if (!drag.Moved && Distance(drag.From, point) < reach / 2)
            {
                return;
            }

            drag.Moved = true;
            var layer = _selection[0];
            var end = shift ? Constrain45(drag.From, point) : point;
            drag.Change!.Show(t => t.UpdateLayer(layer, l => ((ShapeLayer)l) with { Fill = GradientHandles.Drawn(drag.Start, layer, drag.From, end) }));
            OnChanged();
            return;
        }

        var gradient = drag.Gradient!;
        var (part, index) = (drag.GradientPart, drag.GradientIndex);
        var to = (part, shift) switch
        {
            (GradientPart.Start, true) => Constrain45(gradient.End, point),
            (GradientPart.End, true) => Constrain45(gradient.Start, point),
            _ => point,
        };
        drag.Moved = true;
        if (part == GradientPart.Stop && gradient.Stops.Count > 2 && OffLine(gradient, point) > reach * 6)
        {
            drag.Change!.Show(t => t.UpdateLayer(gradient.Layer, l => ((ShapeLayer)l) with { Fill = WithoutStop(((ShapeLayer)l).Fill!, index) }));
        }
        else
        {
            drag.Change!.Show(t => t.UpdateLayer(gradient.Layer, l => ((ShapeLayer)l) with { Fill = gradient.Dragged(drag.Start, part, index, to) }));
        }

        OnChanged();
    }

    // How far a point is from a gradient's line, square across it.
    private static double OffLine(GradientHandles gradient, PointD point)
    {
        var (dx, dy) = (gradient.End.X - gradient.Start.X, gradient.End.Y - gradient.Start.Y);
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        return length == 0 ? Distance(gradient.Start, point) : Math.Abs(((point.X - gradient.Start.X) * dy) - ((point.Y - gradient.Start.Y) * dx)) / length;
    }

    private static Paint WithoutStop(Paint fill, int index) => fill switch
    {
        LinearGradient l => l with { Stops = l.Stops.RemoveAt(index) },
        RadialGradient r => r with { Stops = r.Stops.RemoveAt(index) },
        _ => fill,
    };

    /// <summary>Whether the template's ruler guides show: hidden ones can't be picked, and nothing snaps to them.</summary>
    public bool GuidesShown { get; set; } = true;

    /// <summary>Whether the guides are locked: they show, and layers snap to them, but they can't be dragged.</summary>
    public bool GuidesLocked { get; set; }

    /// <summary>The guide within <paramref name="reach"/> of a point that a press would pick up, if any.</summary>
    public int? GuideAt(PointD point, double reach)
    {
        if (!GuidesShown || GuidesLocked)
        {
            return null;
        }

        var guides = Template.Guides;
        for (var i = guides.Count - 1; i >= 0; i--)
        {
            var at = guides[i].Axis == GuideAxis.Vertical ? point.X : point.Y;
            if (Math.Abs(at - guides[i].At.Points) <= reach)
            {
                return i;
            }
        }

        return null;
    }

    /// <summary>
    /// Starts dragging a guide: a new one out of a ruler (<paramref name="index"/> null), or one already there. It follows
    /// the pointer, snapping to the card's edges and layers; <see cref="Release(bool)"/> over a ruler takes it away.
    /// </summary>
    public void PressGuide(int? index, GuideAxis axis, PointD point)
    {
        Cancel();
        FinishPen();
        var template = Template;
        var change = Begin(index is null ? EditLabels.AddGuide : EditLabels.MoveGuide);
        var at = index is { } i ? template.Guides[i] : new Guide(axis, GuidePlace(axis == GuideAxis.Vertical ? point.X : point.Y));
        _drag = new Drag(DragKind.Guide, point, template, change, Grip.None) { GuideIndex = index ?? template.Guides.Count, GuideAxis = at.Axis };
        if (index is null)
        {
            change.Show(t => t with { Guides = t.Guides.Add(at) });
        }

        OnChanged();
    }

    // A guide following the pointer, snapping to the card's lines and layers (not to other guides) within reach.
    private void DragGuide(Drag drag, PointD point, double reach)
    {
        drag.Lines ??= SnapLines.For(drag.Start, [], guides: false);
        var vertical = drag.GuideAxis == GuideAxis.Vertical;
        var at = vertical ? point.X : point.Y;
        var nearest = (vertical ? drag.Lines.X : drag.Lines.Y).Select(l => (double?)l).MinBy(l => Math.Abs(l!.Value - at));
        var snapped = nearest is { } n && Math.Abs(n - at) <= reach;
        Guides = snapped ? new Snap(0, 0, vertical ? nearest : null, vertical ? null : nearest) : null;
        var guide = new Guide(drag.GuideAxis, snapped ? Length.From(nearest!.Value, LengthUnit.Point) : GuidePlace(at));
        drag.Change!.Show(t => t with { Guides = drag.GuideIndex < drag.Start.Guides.Count ? t.Guides.SetItem(drag.GuideIndex, guide) : drag.Start.Guides.Add(guide) });
        OnChanged();
    }

    // Where a guide dragged freely lands: to the nearest tenth of a millimetre, so rulers and files read cleanly.
    private static Length GuidePlace(double points) =>
        Length.Millimetre(Math.Round((decimal)Length.From(points, LengthUnit.Point).Millimetres, 1));

    public void Press(PointD point, DragKeys keys, double reach)
    {
        Cancel();

        // On the other side of a symmetrical path, the press works on the side that is there.
        _through = ThroughAt(point, keys, reach);
        point = _through?.Apply(point) ?? point;
        if (Tool.IsPenGroup())
        {
            PressPen(point, keys, reach);
            return;
        }

        if (Tool == DesignTool.DirectSelect)
        {
            PressDirect(point, keys, reach);
            return;
        }

        if (Tool == DesignTool.Gradient)
        {
            PressGradient(point, reach);
            return;
        }

        if (Tool != DesignTool.Select)
        {
            _drag = new Drag(DragKind.Draw, point, Template, Begin(EditLabels.AddLayer), Grip.None);
            return;
        }

        if (!keys.HasFlag(DragKeys.Shift) && PressSpread(point, reach))
        {
            return;
        }

        var grip = GripAt(point, reach);

        // A guide is picked up before the layers under it, as Illustrator's (lock guides to stop it), but not from
        // inside the selection: a layer snapped to a guide can still be dragged by its edge.
        if (grip == Grip.None && GuideAt(point, reach) is { } guide)
        {
            PressGuide(guide, Template.Guides[guide].Axis, point);
            return;
        }

        if (grip is Grip.None or Grip.Body)
        {
            var hit = LayerGeometry.HitTest(Template, point, Isolated);
            if (hit is { } id)
            {
                if (keys.HasFlag(DragKeys.Shift))
                {
                    Select(_selection.Contains(id) ? _selection.Where(s => s != id) : _selection.Append(id));
                    return;
                }

                if (!_selection.Contains(id))
                {
                    Select([id]);
                }

                grip = Grip.Body;
            }
            else if (grip == Grip.None)
            {
                if (!keys.HasFlag(DragKeys.Shift))
                {
                    Select([]);
                }

                _drag = new Drag(DragKind.Marquee, point, Template, null, Grip.None) { Before = Selection };
                return;
            }
        }

        var (kind, label) = grip switch
        {
            Grip.Body => (DragKind.Move, EditLabels.MoveLayers),
            Grip.Rotate => (DragKind.Rotate, EditLabels.RotateLayers),
            _ => (DragKind.Resize, EditLabels.ResizeLayer),
        };
        _drag = new Drag(kind, point, Template, Begin(label), grip) { Before = Selection };
    }

    // How far a press may move and still be a click on a point or line, as a part of the reach: two screen pixels.
    private const double Shake = 0.4;

    public void DragTo(PointD point, DragKeys keys, double reach)
    {
        if (_through is not { } through)
        {
            DragHere(point, keys, reach);
            return;
        }

        DragHere(through.Apply(point), keys, reach);
        if (Guides is not null)
        {
            Guides = Reflected(Guides, through);
            OnChanged();
        }
    }

    private void DragHere(PointD point, DragKeys keys, double reach)
    {
        if (_penAdjusting is { } adjusting && _pen is not null)
        {
            AdjustPen(adjusting, point, keys, reach);
            return;
        }

        if (_penDragging is { } index && _pen is { } pen)
        {
            // A click with a slight shake is still a click: no tiny handles.
            if (_penMoved || Distance(_penLast, point) > reach * Shake)
            {
                _penMoved = true;
                DragPen(pen, index, point, keys);
                OnChanged();
            }

            return;
        }

        if (_drag is not { } drag)
        {
            return;
        }

        if (drag.Kind is DragKind.Anchor or DragKind.Bend or DragKind.Convert && !drag.Moved)
        {
            // Nor does a shaky click move a point, or make a rectangle a path.
            if (Distance(drag.From, point) <= reach * Shake)
            {
                return;
            }

            drag.Moved = true;
        }

        switch (drag.Kind)
        {
            case DragKind.Marquee:
                Marquee = RectD.Around([drag.From, point]);
                if (Tool == DesignTool.DirectSelect)
                {
                    // Direct selection's box picks the anchors inside it, selecting their paths, as Illustrator's.
                    var area = Marquee.Value;
                    var inside = Reachable(drag.Start)
                        .SelectMany(layer => OnCard(drag.Start, layer.Id)!.SelectMany((figure, f) => figure.Anchors
                            .Select((a, i) => (Ref: new AnchorRef(layer.Id, f, i), a.At)))
                            .Where(a => area.Contains(a.At) || MirrorOf(drag.Start, layer.Id)?.Reflections.Any(r => area.Contains(r.Apply(a.At))) == true)
                            .Select(a => a.Ref))
                        .ToList();
                    var layers = inside.Select(a => a.Layer).Distinct().ToList();
                    Select(drag.Before.Concat(layers).Concat(LayerGeometry.InArea(drag.Start, area, Isolated).Where(id => drag.Start.FindLayer(id) is not PathLayer)));
                    _anchors = [.. drag.BeforeAnchors.Except(inside), .. inside];
                    OnChanged();
                }
                else
                {
                    Select(drag.Before.Concat(LayerGeometry.InArea(drag.Start, Marquee.Value, Isolated)));
                }

                break;
            case DragKind.Move:
                MoveTo(drag, point, keys, reach);
                break;
            case DragKind.Resize:
                ResizeTo(drag, point, keys, reach);
                break;
            case DragKind.Rotate:
                RotateTo(drag, point, keys);
                break;
            case DragKind.Draw:
                DrawTo(drag, point, keys);
                break;
            case DragKind.Art:
                MoveArt(drag, point);
                break;
            case DragKind.Guide:
                DragGuide(drag, point, reach);
                break;
            case DragKind.Spacing or DragKind.Swap:
                DragSpread(drag, point);
                break;
            case DragKind.GradientPart or DragKind.GradientDraw:
                DragGradient(drag, point, keys, reach);
                break;
            case DragKind.Convert:
                var handle = (LayerGeometry.ToCard(drag.Start, drag.Anchor.Layer).Invert() ?? Affine.Identity).Apply(keys.HasFlag(DragKeys.Shift) ? Constrain45(drag.From, point) : point);
                drag.Change!.Show(t => PathEdits.Convert(t, drag.Anchor, handle));
                OnChanged();
                break;
            case DragKind.Axis:
                DragAxis(drag, point, keys, reach);
                break;
            case DragKind.Bend:
                var intoLayer = LayerGeometry.ToCard(drag.Start, drag.Anchor.Layer).Invert() ?? Affine.Identity;
                var pull = intoLayer.Apply(keys.HasFlag(DragKeys.Shift) ? Constrain45(drag.From, point) : point) - intoLayer.Apply(drag.From);
                drag.Change!.Show(t => PathEdits.BendSegment(t, drag.Anchor.Layer, drag.Anchor.Figure, drag.Anchor.Index, drag.Along, pull.X, pull.Y));
                OnChanged();
                break;
            case DragKind.Anchor when drag.Part == AnchorPart.Point:
                // Every picked anchor moves with the one in hand; Shift keeps the move to 45° steps; otherwise the one in
                // hand lines up with other points.
                var to = keys.HasFlag(DragKeys.Shift) ? Constrain45(drag.From, point) : point;
                Guides = null;
                if (!keys.HasFlag(DragKeys.Shift))
                {
                    var inHand = PathEdits.AnchorsOf(drag.Start.FindLayer(drag.Anchor.Layer))![drag.Anchor.Figure].Anchors[drag.Anchor.Index].At;
                    var startAt = LayerGeometry.ToCard(drag.Start, drag.Anchor.Layer).Apply(inHand);
                    var (snappedAt, shown) = SnapPoint(new PointD(startAt.X + to.X - drag.From.X, startAt.Y + to.Y - drag.From.Y), drag.BeforeAnchors, reach);
                    to = new PointD(drag.From.X + snappedAt.X - startAt.X, drag.From.Y + snappedAt.Y - startAt.Y);
                    Guides = shown;
                }

                var by = to - drag.From;

                // On the other side of a symmetrical path, anything else picked follows the pointer itself.
                var pointer = _through is { } side ? side.Apply(to) - side.Apply(drag.From) : by;
                drag.Change!.Show(t => MoveAnchors(drag.Start, t, drag.BeforeAnchors, pointer.X, pointer.Y, drag.Anchor.Layer, by));
                OnChanged();
                break;
            case DragKind.Anchor:
                var anchorAt = PathEdits.AnchorsOf(drag.Start.FindLayer(drag.Anchor.Layer))![drag.Anchor.Figure].Anchors[drag.Anchor.Index].At;
                var toLayer = LayerGeometry.ToCard(drag.Start, drag.Anchor.Layer);
                var target = keys.HasFlag(DragKeys.Shift) ? Constrain45(toLayer.Apply(anchorAt), point) : point;
                var local = (toLayer.Invert() ?? Affine.Identity).Apply(target);
                if (drag.Start.FindLayer(drag.Anchor.Layer) is PathLayer { Mirror: { } mirror } half
                    && PathSymmetry.SeamAt(mirror, PathEdits.Anchors(half.Path)[drag.Anchor.Figure], drag.Anchor.Index) is var (axis, _)
                    && PathSymmetry.Square(axis, anchorAt, local) is var square && Distance(toLayer.Apply(square), target) <= reach)
                {
                    local = square; // nearly smooth across the axis: smooth
                }

                drag.Change!.Show(t => PathEdits.MoveAnchor(t, drag.Anchor, drag.Part, local, independent: drag.Alone || keys.HasFlag(DragKeys.Alt)));
                OnChanged();
                break;
        }
    }

    /// <summary>Tells the session where the pointer is when no button is down, for the pen's preview line.</summary>
    public void Hover(PointD point, DragKeys keys = DragKeys.None, double reach = 0)
    {
        if (_pen is not { } pen)
        {
            return;
        }

        // Where the next point would go: onto the point it would close or join; with Shift, on a 45° line from the last;
        // otherwise lined up with the points it would snap to, showing them. Nowhere when a click wouldn't add one.
        (PenHover, _penLeadsTo, Guides) = (null, null, null);
        var through = ThroughAt(point, keys, reach);
        point = through?.Apply(point) ?? point;
        var target = PenAt(point, keys, reach);
        switch (target.Action)
        {
            case PenAction.Close:
                (PenHover, _penLeadsTo) = (pen[0].At, pen[0]);
                break;
            case PenAction.Join:
                (PenHover, _penLeadsTo) = (target.End!.FromEnd[0].At, target.End.FromEnd[0]);
                break;
            case PenAction.AddPoint when keys.HasFlag(DragKeys.Shift):
                PenHover = Constrain45(pen[^1].At, point);
                break;
            case PenAction.AddPoint:
                (var at, var shown) = reach > 0 ? SnapPoint(point, [], reach) : (point, null);
                (PenHover, Guides) = (at, through is { } side ? Reflected(shown, side) : shown);
                break;
        }

        PenHover = PenHover is { } next && _penMirror is { } mirror ? mirror.Kept(pen, next) : PenHover;

        OnChanged();
    }

    /// <summary>
    /// Ends the path the pen is drawing (Enter, Esc, or another tool), as an open path, and selects it. A path
    /// of one anchor is dropped.
    /// </summary>
    public void FinishPen() => FinishPen(closed: false);

    private void FinishPen(bool closed)
    {
        if (_pen is not { } pen)
        {
            return;
        }

        var (continues, mirror) = (_penContinues, _penMirror);
        ClearPen();
        if (continues is not null && pen.Count < 2)
        {
            _commands.Apply(EditLabels.EditPath, TemplateId, t => PathEdits.RemoveFigure(t, continues.Layer, continues.Figure)); // its points taken back to the last
        }
        else if (continues is not null)
        {
            // Back into the path it came from, the same way round as before.
            var figure = new AnchorFigure(pen, closed);
            _commands.Apply(EditLabels.EditPath, TemplateId, t => PathEdits.ReplaceFigure(t, continues.Layer, continues.Figure, InLayer(t, continues.Layer, continues.AtStart ? PathEdits.Reverse(figure) : figure)));
            _selection = [continues.Layer];
        }
        else if (pen.Count >= 2)
        {
            var layer = PathEdits.NewPath(_names.Path, pen, closed, null, NewShapes.Stroke);
            if (mirror?.Mirror is var (x, y))
            {
                layer = layer with { Mirror = new PathMirror(x - layer.Transform.X, y - layer.Transform.Y) };
            }

            // White inside when it is closed, as a symmetrical one can be with its reflection.
            layer = layer.Outline.Figures.All(f => f.Closed) ? layer with { Fill = NewShapes.Fill } : layer;
            _commands.Apply(EditLabels.DrawPath, TemplateId, t => TemplateEdits.AddInside(t, layer, InsertionParent));
            _selection = [layer.Id];
        }

        OnChanged();
    }

    /// <summary>What a click of the pen at <paramref name="point"/> would do, for the pointer to show, as Illustrator's.</summary>
    public PenAction PenActionAt(PointD point, DragKeys keys, double reach) => PenAt(ThroughAt(point, keys, reach)?.Apply(point) ?? point, keys, reach).Action;

    // What a pen click does at a point, and on what: decided in one place for the press and the pointer.
    private PenTarget PenAt(PointD point, DragKeys keys, double reach)
    {
        if (_pen is { } pen)
        {
            if (keys.HasFlag(DragKeys.Ctrl))
            {
                return PenPartAt(pen, point, reach) ?? new(PenAction.End);
            }

            if (pen.Count >= 2 && Distance(pen[0].At, point) <= reach)
            {
                return new(PenAction.Close);
            }

            if (Distance(pen[^1].At, point) <= reach)
            {
                return new(PenAction.DropHandle);
            }

            // A symmetrical path only joins its own other ends: another layer's wouldn't be symmetrical with it.
            if (OpenEndAt(point, reach) is { } other && (other.Layer != _penContinues?.Layer || other.Figure != _penContinues?.Figure)
                && (other.Layer == _penContinues?.Layer || (_penMirror is null && MirrorOf(Template, other.Layer) is null)))
            {
                return new(PenAction.Join, End: other);
            }

            return new(PenAction.AddPoint);
        }

        if (keys.HasFlag(DragKeys.Ctrl))
        {
            return new(PenAction.DirectSelect);
        }

        if (Tool != DesignTool.Pen)
        {
            return PointToolAt(point, keys, reach);
        }

        // On the selected paths and shapes the pen adds and removes points, or with Alt converts them. Shift, which keeps a
        // new path's points in line, starts one there all the same.
        var alt = keys.HasFlag(DragKeys.Alt);
        if (alt && HandleAt(point, reach) is { } handle)
        {
            return new(PenAction.MoveHandle, Anchor: handle.Anchor, Part: handle.Part);
        }

        if (AnchorAt(point, reach) is { } anchor)
        {
            if (alt)
            {
                return new(PenAction.Convert, Anchor: anchor);
            }

            if (OpenEndAt(point, reach)?.Layer != anchor.Layer && !keys.HasFlag(DragKeys.Shift))
            {
                return new(PenAction.DeleteAnchor, Anchor: anchor);
            }
        }
        else if (!keys.HasFlag(DragKeys.Shift) && SegmentAt(point, reach) is { } line)
        {
            return new(alt ? PenAction.Bend : PenAction.AddAnchor, Anchor: new AnchorRef(line.Layer, line.Figure, line.Segment), T: line.T);
        }

        return OpenEndAt(point, reach) is { } end ? new(PenAction.Continue, End: end) : new(PenAction.Start);
    }

    // What of the path in hand Ctrl would take: a handle that shows, a point, or a line to bend.
    private PenTarget? PenPartAt(List<Anchor> pen, PointD point, double reach)
    {
        if (PenHandles.FirstOrDefault(h => Distance(h.At, point) <= reach) is { From: var from, At: var at } handle && from != at)
        {
            return new(PenAction.Adjust, Anchor: handle.Anchor, Part: handle.Part);
        }

        var index = pen.FindIndex(a => Distance(a.At, point) <= reach);
        return index >= 0 ? new(PenAction.Adjust, Anchor: new AnchorRef(default, 0, index))
            : PathEdits.SegmentAt([new AnchorFigure(pen, false)], point, reach) is { } line ? new(PenAction.Adjust, Anchor: new AnchorRef(default, 0, line.Segment), T: line.T, OnLine: true)
            : null;
    }

    // What the tools under the pen do at a point: on the selected paths and shapes first, then on any other in reach.
    private PenTarget PointToolAt(PointD point, DragKeys keys, double reach)
    {
        var tool = (Tool, keys.HasFlag(DragKeys.Alt)) switch
        {
            // Alt turns one into the other, as in Illustrator.
            (DesignTool.AddAnchor, true) => DesignTool.DeleteAnchor,
            (DesignTool.DeleteAnchor, true) => DesignTool.AddAnchor,
            var (same, _) => same,
        };
        if (tool == DesignTool.AnchorPoint && HandleAt(point, reach) is { } handle)
        {
            return new(PenAction.MoveHandle, Anchor: handle.Anchor, Part: handle.Part);
        }

        var template = Template;
        var selected = EditablePaths;
        var others = Reachable(template).Reverse().Where(l => !selected.Any(s => s.Layer == l.Id)).Select(l => (Layer: l.Id, Figures: OnCard(template, l.Id)!));
        foreach (var (layer, figures) in selected.Concat(others))
        {
            if (AnchorAt(layer, figures, point, reach) is { } anchor)
            {
                var figure = figures[anchor.Figure];
                var end = !figure.Closed && (anchor.Index == 0 || anchor.Index == figure.Anchors.Count - 1);
                return tool switch
                {
                    DesignTool.DeleteAnchor => new(PenAction.DeleteAnchor, Anchor: anchor),
                    DesignTool.AnchorPoint => new(PenAction.Convert, Anchor: anchor),
                    DesignTool.Scissors when !end => new(PenAction.Cut, Anchor: anchor),
                    _ => new(PenAction.None),
                };
            }

            if (PathEdits.SegmentAt(figures, point, reach) is { } line)
            {
                PenAction? action = tool switch
                {
                    DesignTool.AddAnchor => PenAction.AddAnchor,
                    DesignTool.AnchorPoint => PenAction.Bend,
                    DesignTool.Scissors => PenAction.Cut,
                    _ => null,
                };
                if (action is { } does)
                {
                    return new(does, Anchor: new AnchorRef(layer, line.Figure, line.Segment), T: line.T, OnLine: true);
                }
            }
        }

        return new(PenAction.None);
    }

    private void PressPen(PointD point, DragKeys keys, double reach)
    {
        _penLast = point;
        (_penOutOnly, _penMoved, _penAdjusting, _penPicked, PenHover, _penLeadsTo) = (false, false, null, null, null, null);
        var target = PenAt(point, keys, reach);
        if (target.Action is PenAction.Close or PenAction.DropHandle or PenAction.AddPoint or PenAction.Adjust)
        {
            RecordPen();
        }

        // Working on a path that wasn't selected selects it.
        if (target.Anchor is { Layer: var worked } && _pen is null && !_selection.Contains(worked))
        {
            Select([worked]);
        }

        switch (target.Action)
        {
            case PenAction.Adjust:
                var part = target.Anchor!.Value;
                _penAdjusting = new PenAdjustment(point, [.. _pen!], part.Index, target.OnLine ? null : target.Part, target.T);
                _penPicked = target.OnLine ? null : part.Index;
                break;
            case PenAction.Close:
                _penClosing = true;
                _penDragging = 0;
                break;
            case PenAction.DropHandle:
                // The last point again: its outgoing handle goes, so the next segment starts straight; a drag pulls
                // out a new one on its own.
                var pen = _pen!;
                pen[^1] = pen[^1] with { Out = pen[^1].At };
                _penDragging = pen.Count - 1;
                _penOutOnly = true;
                break;
            case PenAction.Join:
                // The end of another open path: the two become one.
                JoinPen(target.End!);
                return;
            case PenAction.End:
                // Ctrl+click away from the path ends it, open.
                FinishPen();
                return;
            case PenAction.AddPoint:
                var drawing = _pen!;
                var placed = keys.HasFlag(DragKeys.Shift) ? Constrain45(drawing[^1].At, point) : SnapPoint(point, [], reach).Point;
                drawing.Add(Anchor.Corner(_penMirror?.Kept(drawing, placed) ?? placed));
                _penDragging = drawing.Count - 1;
                Guides = null;
                break;
            case PenAction.DirectSelect:
                // Ctrl holds direct selection for this press, as in Illustrator; the pen comes back on release.
                _momentaryFrom = _tool;
                _tool = DesignTool.DirectSelect;
                PressDirect(point, keys & ~DragKeys.Ctrl, reach);
                if (_drag is null)
                {
                    _tool = _momentaryFrom.Value;
                    _momentaryFrom = null;
                }

                return;
            case PenAction.Convert:
                // Alt on a selected path's anchor converts it: a click makes it a corner, a drag pulls out handles.
                var converted = target.Anchor!.Value;
                _drag = new Drag(DragKind.Convert, point, Template, Begin(EditLabels.EditPath), Grip.None) { Anchor = converted };
                if (PathEdits.AnchorsOf(Template.FindLayer(converted.Layer))![converted.Figure].Anchors[converted.Index].HasHandles)
                {
                    _drag.Change!.Show(t => PathEdits.Convert(t, converted, null));
                }

                SelectedAnchor = converted;
                break;
            case PenAction.MoveHandle:
                _drag = new Drag(DragKind.Anchor, point, Template, Begin(EditLabels.EditPath), Grip.None) { Anchor = target.Anchor!.Value, Part = target.Part, Alone = true };
                break;
            case PenAction.Bend:
                var bent = target.Anchor!.Value;
                (_anchors, _lines) = ([], [new SegmentRef(bent.Layer, bent.Figure, bent.Index)]);
                _drag = new Drag(DragKind.Bend, point, Template, Begin(EditLabels.EditPath), Grip.None) { Anchor = bent, Along = target.T };
                break;
            case PenAction.Cut:
                var place = target.Anchor!.Value;
                CutPaths(t => target.OnLine
                    ? PathEdits.Cut(PathEdits.AddAnchor(t, place.Layer, place.Figure, place.Index, target.T), [place with { Index = place.Index + 1 }])
                    : PathEdits.Cut(t, [place]));
                break;
            case PenAction.None:
                // Away from any path: the tools under the pen pick what is there, to show its points.
                if (LayerGeometry.HitTestDeep(Template, point, Isolated) is { } hit)
                {
                    Select([hit]);
                }

                return;
            case PenAction.DeleteAnchor:
                var deleted = target.Anchor!.Value;
                (_anchors, _lines) = ([], []);
                _commands.Apply(EditLabels.DeleteAnchor, TemplateId, t => PathEdits.DeleteAnchor(t, deleted));
                break;
            case PenAction.AddAnchor:
                var on = target.Anchor!.Value;
                (_anchors, _lines) = ([], []);
                _commands.Apply(EditLabels.AddAnchor, TemplateId, t => PathEdits.AddAnchor(t, on.Layer, on.Figure, on.Index, target.T));
                break;
            case PenAction.Continue:
                // The end of an open path: the pen carries it on from there.
                var end = target.End!;
                _pen = [.. PathEdits.Reverse(new AnchorFigure(end.FromEnd, false)).Anchors]; // the end clicked comes last
                _penContinues = end;
                _penMirror = MirrorOf(Template, end.Layer);
                _penDragging = _pen.Count - 1;
                _penOutOnly = true;
                _selection = [];
                break;
            default:
                _penMirror = NewPenMirror();
                _pen = [Anchor.Corner(SnapPoint(point, [], reach).Point)];
                _penDragging = 0;
                _selection = [];
                Guides = null;
                break;
        }

        OnChanged();
    }

    private sealed record PenTarget(PenAction Action, OpenEnd? End = null, AnchorRef? Anchor = null, AnchorPart Part = AnchorPart.Point, double T = 0, bool OnLine = false);

    /// <summary>What Ctrl took of the path being drawn: a part of an anchor, or (no part) the line from it, and how far along.</summary>
    private sealed record PenAdjustment(PointD From, IReadOnlyList<Anchor> Start, int Index, AnchorPart? Part, double T);

    // Ctrl while drawing: moves a point, a handle or a line of the path in hand, as direct selection moves a finished one's.
    private void AdjustPen(PenAdjustment adjusting, PointD point, DragKeys keys, double reach)
    {
        if (!_penMoved && Distance(adjusting.From, point) <= reach * Shake)
        {
            return;
        }

        _penMoved = true;
        Guides = null;
        var anchors = adjusting.Start.ToList();
        var anchor = anchors[adjusting.Index];
        var shift = keys.HasFlag(DragKeys.Shift);
        switch (adjusting.Part)
        {
            case null:
                var pull = (shift ? Constrain45(adjusting.From, point) : point) - adjusting.From;
                anchors = [.. PathEdits.Bend(new AnchorFigure(anchors, false), adjusting.Index, adjusting.T, pull.X, pull.Y, keys.HasFlag(DragKeys.Alt)).Anchors];
                break;
            case AnchorPart.Point:
                var to = shift ? Constrain45(anchor.At, point) : point;
                if (!shift)
                {
                    (to, Guides) = SnapPoint(point, [], reach);
                }

                anchors[adjusting.Index] = PathEdits.Move(anchor, AnchorPart.Point, to);
                break;
            case { } part:
                anchors[adjusting.Index] = PathEdits.Move(anchor, part, shift ? Constrain45(anchor.At, point) : point, keys.HasFlag(DragKeys.Alt));
                break;
        }

        _pen = anchors;
        OnChanged();
    }

    // Cuts paths, and selects the pieces.
    private void CutPaths(Func<Template, Template> cut) => Divide(EditLabels.CutPath, cut);

    // An edit that may leave a selected path in pieces, in new layers: they are selected with it, and no points are picked.
    private void Divide(string label, Func<Template, Template> edit)
    {
        var before = Template.AllLayers().Select(l => l.Id).ToHashSet();
        _commands.Apply(label, TemplateId, edit);
        (_anchors, _lines) = ([], []);
        _selection = [.. Selection, .. Template.AllLayers().Select(l => l.Id).Where(id => !before.Contains(id))];
        OnChanged();
    }

    private void PressDirect(PointD point, DragKeys keys, double reach)
    {
        // A handle that shows, then any anchor of a selected path.
        var template = Template;
        if (HandleAt(point, reach) is { } handle)
        {
            _drag = new Drag(DragKind.Anchor, point, template, Begin(EditLabels.EditPath), Grip.None) { Anchor = handle.Anchor, Part = handle.Part };
            return;
        }

        if (AnchorAt(point, reach) is { } anchor)
        {
            PressAnchor(anchor, point, keys, template);
            return;
        }

        if (SymmetryLineAt(point, reach) is { } line)
        {
            _drag = new Drag(DragKind.Axis, point, template, Begin(EditLabels.EditSymmetry), Grip.None) { Anchor = new AnchorRef(line.Layer, 0, 0), Axis = line.Axis };
            return;
        }

        if (GuideAt(point, reach) is { } guide)
        {
            PressGuide(guide, template.Guides[guide].Axis, point);
            return;
        }

        if (SegmentAt(point, reach) is { } segment)
        {
            PressSegment(segment.Layer, segment.Figure, segment.Segment, segment.T, point, keys, template);
            return;
        }

        if (!keys.HasFlag(DragKeys.Shift))
        {
            (_anchors, _lines) = ([], []);
        }

        if (LayerGeometry.HitTestDeep(template, point, Isolated) is { } hit)
        {
            if (!keys.HasFlag(DragKeys.Shift) && Art is { } art && template.FindLayer(hit) is ArtFrameLayer frame && CurrentCrop(frame) is { } crop)
            {
                Select([hit]);
                _drag = new Drag(DragKind.Art, point, template, null, Grip.Body)
                {
                    Gesture = _commands.Document.BeginGesture(EditLabels.PlaceArt),
                    ArtCard = art.Card,
                    ArtStart = crop,
                    Frame = hit,
                };
                return;
            }

            if (keys.HasFlag(DragKeys.Shift))
            {
                Select(_selection.Contains(hit) ? _selection.Where(s => s != hit) : _selection.Append(hit));
                return;
            }

            if (!_selection.Contains(hit))
            {
                Select([hit]);
            }

            _drag = new Drag(DragKind.Move, point, template, Begin(EditLabels.MoveLayers), Grip.Body) { Before = Selection };
            return;
        }

        if (!keys.HasFlag(DragKeys.Shift))
        {
            Select([]);
        }

        _drag = new Drag(DragKind.Marquee, point, template, null, Grip.None) { Before = Selection, BeforeAnchors = SelectedAnchors };
    }

    /// <summary>What direct selection would take hold of at a point of the card, for the pointer's look.</summary>
    public PathPart PathPartAt(PointD point, double reach) => PartAt(ThroughAt(point, DragKeys.None, reach)?.Apply(point) ?? point, reach);

    private PathPart PartAt(PointD point, double reach) =>
        Tool != DesignTool.DirectSelect ? PathPart.None
        : HandleAt(point, reach) is not null ? PathPart.Handle
        : AnchorAt(point, reach) is not null ? PathPart.Anchor
        : SegmentAt(point, reach) is not null ? PathPart.Segment
        : PathPart.None;

    /// <summary>The point or handle a press would work on where the pointer is, for the canvas to light up.</summary>
    public (PointD At, bool IsHandle)? PartUnder(PointD point, DragKeys keys, double reach) =>
        ThroughAt(point, keys, reach) is { } through
            ? PartHere(through.Apply(point), keys, reach) is var (at, isHandle) ? (through.Apply(at), isHandle) : null
            : PartHere(point, keys, reach);

    private (PointD At, bool IsHandle)? PartHere(PointD point, DragKeys keys, double reach)
    {
        if (Tool == DesignTool.DirectSelect)
        {
            return HandleAt(point, reach) is { } over ? (over.At, true) : AnchorAt(point, reach) is { } anchor ? (PlaceOf(anchor), false) : null;
        }

        if (!Tool.IsPenGroup())
        {
            return null;
        }

        var target = PenAt(point, keys, reach);
        return target switch
        {
            { Action: PenAction.Close } => (_pen![0].At, false),
            { Action: PenAction.DropHandle } => (_pen![^1].At, false),
            { End: { } end } => (end.FromEnd[0].At, false),
            { Action: PenAction.DirectSelect } => HandleAt(point, reach) is { } over ? (over.At, true) : AnchorAt(point, reach) is { } anchor ? (PlaceOf(anchor), false) : null,
            { OnLine: true } or { Anchor: null } or { Action: PenAction.AddAnchor or PenAction.Bend } => null,
            { Action: PenAction.Adjust, Anchor: { } a } => (PartOf(_pen![a.Index], target.Part), target.Part != AnchorPart.Point),
            { Anchor: { } a } => (PartOf(OnCard(Template, a.Layer)![a.Figure].Anchors[a.Index], target.Part), target.Part != AnchorPart.Point),
        };

        PointD PlaceOf(AnchorRef a) => OnCard(Template, a.Layer)![a.Figure].Anchors[a.Index].At;
        static PointD PartOf(Anchor a, AnchorPart part) => part switch { AnchorPart.In => a.In, AnchorPart.Out => a.Out, _ => a.At };
    }

    private PathHandle? HandleAt(PointD point, double reach) =>
        ShownHandles.Where(h => Distance(h.At, point) <= reach).Cast<PathHandle?>().FirstOrDefault();

    private AnchorRef? AnchorAt(PointD point, double reach)
    {
        foreach (var (layer, figures) in EditablePaths)
        {
            if (AnchorAt(layer, figures, point, reach) is { } anchor)
            {
                return anchor;
            }
        }

        return null;
    }

    private static AnchorRef? AnchorAt(LayerId layer, IReadOnlyList<AnchorFigure> figures, PointD point, double reach)
    {
        for (var f = 0; f < figures.Count; f++)
        {
            for (var i = 0; i < figures[f].Anchors.Count; i++)
            {
                if (Distance(figures[f].Anchors[i].At, point) <= reach)
                {
                    return new AnchorRef(layer, f, i);
                }
            }
        }

        return null;
    }

    private (LayerId Layer, int Figure, int Segment, double T)? SegmentAt(PointD point, double reach)
    {
        foreach (var (layer, figures) in EditablePaths)
        {
            if (PathEdits.SegmentAt(figures, point, reach) is { } at)
            {
                return (layer, at.Figure, at.Segment, at.T);
            }
        }

        return null;
    }

    // A line of a selected path pressed with direct selection, as in Illustrator: it is picked, so its handles show and Delete
    // deletes it (Shift adds it to what is picked, or lets it go), and a drag bends a curve or moves a straight one. Alt bends a
    // straight one into a curve.
    private void PressSegment(LayerId layer, int figure, int segment, double t, PointD point, DragKeys keys, Template template)
    {
        var line = new SegmentRef(layer, figure, segment);
        var picked = SelectedLines;
        if (keys.HasFlag(DragKeys.Shift) && picked.Contains(line))
        {
            _lines = [.. picked.Where(l => l != line)];
            OnChanged();
            return;
        }

        if (!keys.HasFlag(DragKeys.Shift) && !picked.Contains(line))
        {
            (_anchors, picked) = ([], []);
        }

        _lines = [.. picked.Where(l => l != line), line];
        var anchors = PathEdits.AnchorsOf(template.FindLayer(layer))![figure].Anchors;
        var start = new AnchorRef(layer, figure, segment);
        var straight = anchors[segment].Out == anchors[segment].At && anchors[(segment + 1) % anchors.Count] is var end && end.In == end.At;
        _drag = straight && !keys.HasFlag(DragKeys.Alt)
            ? new Drag(DragKind.Anchor, point, template, Begin(EditLabels.EditPath), Grip.None) { Anchor = start, Part = AnchorPart.Point, BeforeAnchors = PickedAnchors() }
            : new Drag(DragKind.Bend, point, template, Begin(EditLabels.EditPath), Grip.None) { Anchor = start, Along = t };
        OnChanged();
    }

    // An anchor of a selected path pressed with direct selection: Shift adds it to the picked ones or takes it away;
    // otherwise it is picked (alone, unless it already was), and a drag moves every picked anchor.
    private void PressAnchor(AnchorRef anchor, PointD point, DragKeys keys, Template template)
    {
        var picked = SelectedAnchors;
        if (keys.HasFlag(DragKeys.Shift) && picked.Contains(anchor))
        {
            _anchors = [.. picked.Where(a => a != anchor)];
            OnChanged();
            return;
        }

        if (!keys.HasFlag(DragKeys.Shift) && !picked.Contains(anchor))
        {
            (_lines, picked) = ([], []);
        }

        _anchors = [.. picked.Where(a => a != anchor), anchor];
        _drag = new Drag(DragKind.Anchor, point, template, Begin(EditLabels.EditPath), Grip.None) { Anchor = anchor, Part = AnchorPart.Point, BeforeAnchors = PickedAnchors() };
        OnChanged();
    }

    // The picked anchors moved by (dx, dy) on the card, from how they were in `from`; those of `inHand` by `handBy` instead.
    private static Template MoveAnchors(Template from, Template template, IReadOnlyList<AnchorRef> anchors, double dx, double dy, LayerId? inHand = null, PointD handBy = default)
    {
        foreach (var layer in anchors.Select(a => a.Layer).Distinct())
        {
            // All of a rectangle's or ellipse's points: the shape moves as it is, and stays one. A symmetrical path's, too.
            if (from.FindLayer(layer) is not PathLayer { Mirror: null } && anchors.Count(a => a.Layer == layer) == PathEdits.AnchorsOf(from.FindLayer(layer))!.Sum(f => f.Anchors.Count))
            {
                template = TemplateEdits.Move(template, [layer], dx, dy);
                continue;
            }

            var toCard = LayerGeometry.ToCard(from, layer);
            var fromCard = toCard.Invert() ?? Affine.Identity;
            var by = layer == inHand ? handBy : new PointD(dx, dy);
            template = PathEdits.MapAnchors(template, layer, anchors, p => fromCard.Apply(toCard.Apply(p) + by));
        }

        return template;
    }

    // The paths, rectangles and ellipses a click or a direct-selection box can reach into, inside groups too, bottom first:
    // shown, unlocked, inside isolation.
    private IEnumerable<ShapeLayer> Reachable(Template template) =>
        FlattenAll(LayerGeometry.Pickable(template, Isolated)).OfType<ShapeLayer>().Where(p => p is PathLayer or RectangleLayer or EllipseLayer && Reachable(p.Id));

    public void Release() => Release(overRuler: false);

    /// <summary>Ends a drag; a guide let go <paramref name="overRuler"/> goes back into it, as in Illustrator.</summary>
    public void Release(bool overRuler)
    {
        if (_drag is { Kind: DragKind.Guide } guideDrag)
        {
            _drag = null;
            Guides = null;
            if (overRuler && guideDrag.GuideIndex >= guideDrag.Start.Guides.Count)
            {
                guideDrag.Change!.Dispose(); // a new guide never placed
            }
            else
            {
                if (overRuler)
                {
                    guideDrag.Change!.Dispose();
                    _commands.Apply(EditLabels.RemoveGuide, TemplateId, t => t with { Guides = t.Guides.RemoveAt(guideDrag.GuideIndex) });
                }
                else
                {
                    guideDrag.Change!.Finish();
                    guideDrag.Change.Dispose();
                }
            }

            OnChanged();
            return;
        }

        if (_penDragging is not null || _penAdjusting is not null)
        {
            // Drawn to the axis of its symmetry, a path meets its reflection, and is done.
            var meets = _penAdjusting is null && _penDragging is { } placedLast && placedLast == _pen!.Count - 1 && placedLast > 0 && !_penOutOnly
                && _penMirror?.AxisUnder(_pen[^1].At) is not null;
            (_penDragging, _penAdjusting, Guides) = (null, null, null);
            if (_penClosing)
            {
                FinishPen(closed: true);
                return;
            }

            if (meets)
            {
                FinishPen();
                return;
            }

            if (_penPast is [.., var before] && before.SequenceEqual(_pen!))
            {
                _penPast.RemoveAt(_penPast.Count - 1); // nothing came of the press
            }

            OnChanged();
            return;
        }

        if (_drag is not { } drag)
        {
            return;
        }

        _drag = null;
        EndMomentary();
        if (drag.Kind == DragKind.GradientDraw && !drag.Moved)
        {
            drag.Change?.Dispose(); // a click with the Gradient tool only picks the shape
            OnChanged();
            return;
        }

        if (drag.Kind == DragKind.Draw && drag.NewLayer is null)
        {
            // A click without a drag: a shape of a standard size, starting at the click.
            var size = Length.Millimetre(20).Points;
            DrawTo(drag, new PointD(drag.From.X + size, drag.From.Y + size), DragKeys.None);
        }

        drag.Change?.Finish();
        drag.Change?.Dispose();
        if (drag.Gesture is { } gesture)
        {
            gesture.Commit();
            gesture.Dispose();
        }

        if (drag.NewLayer is { } layer)
        {
            Tool = DesignTool.Select;
            Select([layer]);
        }

        Marquee = null;
        Guides = null;
        OnChanged();
    }

    // Back to the tool a Ctrl-press put aside.
    private void EndMomentary()
    {
        if (_momentaryFrom is { } tool)
        {
            _tool = tool;
            _momentaryFrom = null;
        }
    }

    /// <summary>Abandons a drag in progress, putting everything back as it was.</summary>
    public void Cancel()
    {
        if (_drag is not { } drag)
        {
            return;
        }

        _drag = null;
        EndMomentary();
        drag.Change?.Dispose();
        drag.Gesture?.Dispose();
        Marquee = null;
        Guides = null;
        OnChanged();
    }

    // The art follows the pointer inside its frame, measured in the frame's own space (it may be rotated or scaled).
    private void MoveArt(Drag drag, PointD point)
    {
        var toFrame = LayerGeometry.ToCard(drag.Start, drag.Frame).Invert() ?? Affine.Identity;
        var (from, to) = (toFrame.Apply(drag.From), toFrame.Apply(point));
        var start = drag.ArtStart!;
        var offset = new LengthPoint(
            Length.From(start.Offset.X.Points + to.X - from.X, LengthUnit.Point),
            Length.From(start.Offset.Y.Points + to.Y - from.Y, LengthUnit.Point));
        drag.Gesture!.Update(t => t.UpdateCard(drag.ArtCard, c => c.WithArt((c.Art ?? new CardArt()) with { Crop = start with { Offset = offset } })));
        OnChanged();
    }

    /// <summary>Moves the selection by a step, as the arrow keys do.</summary>
    public void Nudge(double dx, double dy)
    {
        // With the tools that edit points, the arrows move the picked anchors and lines.
        if (Tool.EditsPoints() && PickedAnchors() is { Count: > 0 } anchors)
        {
            _commands.Apply(EditLabels.EditPath, TemplateId, t => MoveAnchors(t, t, anchors, dx, dy));
            OnChanged();
            return;
        }

        Act(EditLabels.MoveLayers, t => TemplateEdits.Move(t, Selection, dx, dy));
    }

    /// <summary>
    /// Join, as Illustrator's (Ctrl+J): with one open figure among the selected paths, closes it; with two or more,
    /// joins the two whose ends are nearest into one, in the upper layer. False when there is nothing open to join.
    /// </summary>
    public bool Join()
    {
        var template = Template;
        var symmetrical = Selection.Where(id => template.FindLayer(id) is PathLayer { Mirror: not null }).ToList();
        if (symmetrical.Count > 0 && Selection.Count(id => template.FindLayer(id) is PathLayer) == 1)
        {
            // On its own, a symmetrical path joins its other side.
            if (JoinedToReflection(template, symmetrical[0]) is not { } closed)
            {
                return false;
            }

            _commands.Apply(EditLabels.JoinPaths, TemplateId, _ => closed);
            OnChanged();
            return true;
        }

        // With others, it is joined as the whole path it shows.
        template = symmetrical.Aggregate(template, (t, id) => t.UpdateLayer(id, l => PathSymmetry.WithMirror((PathLayer)l, null)));
        var open = Selection.Select(template.FindLayer).OfType<PathLayer>()
            .SelectMany(layer => PathEdits.Anchors(layer.Path).Select((figure, index) => (layer, index, figure)))
            .Where(f => !f.figure.Closed && f.figure.Anchors.Count >= 2)
            .Select(f =>
            {
                var toCard = LayerGeometry.ToCard(template, f.layer.Id);
                return (Layer: f.layer.Id, Figure: f.index, OnCard: f.figure with { Anchors = [.. f.figure.Anchors.Select(a => a.Map(toCard.Apply))] });
            })
            .ToList();
        if (open.Count == 0)
        {
            return false;
        }

        if (open.Count == 1)
        {
            var (layer, figure, onCard) = open[0];
            var whole = template;
            _commands.Apply(EditLabels.JoinPaths, TemplateId, _ => PathEdits.ReplaceFigure(whole, layer, figure, InLayer(whole, layer, onCard with { Closed = true })));
            OnChanged();
            return true;
        }

        // The pair of figures, and which ends, that are nearest: each figure turned so the ends meet in the middle.
        var best = (Distance: double.MaxValue, A: 0, B: 0, ReverseA: false, ReverseB: false);
        for (var a = 0; a < open.Count; a++)
        {
            for (var b = a + 1; b < open.Count; b++)
            {
                foreach (var reverseA in new[] { false, true })
                {
                    foreach (var reverseB in new[] { false, true })
                    {
                        var end = reverseA ? open[a].OnCard.Anchors[0].At : open[a].OnCard.Anchors[^1].At;
                        var start = reverseB ? open[b].OnCard.Anchors[^1].At : open[b].OnCard.Anchors[0].At;
                        if (Distance(end, start) < best.Distance)
                        {
                            best = (Distance(end, start), a, b, reverseA, reverseB);
                        }
                    }
                }
            }
        }

        var first = open[best.A];
        var second = open[best.B];
        var tail = best.ReverseA ? PathEdits.Reverse(first.OnCard).Anchors : first.OnCard.Anchors;
        var head = best.ReverseB ? PathEdits.Reverse(second.OnCard).Anchors : second.OnCard.Anchors;
        var joined = new List<Anchor>(tail);
        if (best.Distance < 0.01)
        {
            // Ends on the same spot become one anchor, its handles from both sides.
            joined[^1] = joined[^1] with { Out = head[0].Out };
            joined.AddRange(head.Skip(1));
        }
        else
        {
            joined.AddRange(head);
        }

        // Into the upper of the two layers; the other figure goes (and its layer, if that was its last).
        var keep = Order(template, first.Layer) >= Order(template, second.Layer) ? first : second;
        var drop = keep == first ? second : first;
        _commands.Apply(EditLabels.JoinPaths, TemplateId, _ => PathEdits.RemoveFigure(
            PathEdits.ReplaceFigure(template, keep.Layer, keep.Figure, InLayer(template, keep.Layer, new AnchorFigure(joined, false))),
            drop.Layer,
            drop.Figure));
        _selection = [keep.Layer];
        OnChanged();
        return true;
    }

    // Where a layer comes in the template's drawing order, counting into groups: higher is nearer the top.
    private static int Order(Template template, LayerId id) => FlattenAll(template.Layers).TakeWhile(l => l.Id != id).Count();

    private static IEnumerable<Layer> FlattenAll(IEnumerable<Layer> layers) =>
        layers.SelectMany(l => l is GroupLayer g ? [l, .. FlattenAll(g.Layers)] : new[] { l });

    /// <summary>Makes the picked points corners: their handles go.</summary>
    public void MakeCorners() => EditPicked(EditLabels.EditPath, PathEdits.Corner);

    /// <summary>Makes the picked points smooth, giving handles to those with none.</summary>
    public void MakeSmooth() => EditPicked(EditLabels.EditPath, PathEdits.Smooth);

    /// <summary>Removes the picked points, joining what is either side, so the path stays whole (the pen's −).</summary>
    public void RemovePoints()
    {
        EditPicked(EditLabels.DeleteAnchor, PathEdits.DeleteAnchors);
        SelectedAnchor = null;
        OnChanged();
    }

    /// <summary>Whether a picked point can be cut at: any but the ends of an open path.</summary>
    public bool CanCutPoints
    {
        get
        {
            var template = Template;
            return SelectedAnchors.Any(a => PathEdits.AnchorsOf(template.FindLayer(a.Layer))![a.Figure] is var figure
                && (figure.Closed || (a.Index > 0 && a.Index < figure.Anchors.Count - 1)));
        }
    }

    /// <summary>Cuts the paths at the picked points, as the Scissors do.</summary>
    public void CutAtPoints()
    {
        if (CanCutPoints)
        {
            var picked = SelectedAnchors;
            CutPaths(t => PathEdits.Cut(t, picked));
        }
    }

    /// <summary>Where the picked points are on the card, in points from its top left; one for each.</summary>
    public IReadOnlyList<PointD> PickedPlaces
    {
        get
        {
            var template = Template;
            return [.. SelectedAnchors.Select(a => LayerGeometry.ToCard(template, a.Layer).Apply(PathEdits.AnchorsOf(template.FindLayer(a.Layer))![a.Figure].Anchors[a.Index].At))];
        }
    }

    /// <summary>
    /// Puts every picked point at <paramref name="x"/> across the card, or <paramref name="y"/> down it, or both, handles and
    /// all; one that is null stays as it is.
    /// </summary>
    public void PlacePoints(double? x, double? y)
    {
        var moves = SelectedAnchors.Zip(PickedPlaces, (a, at) => (Anchor: a, By: new PointD((x ?? at.X) - at.X, (y ?? at.Y) - at.Y))).Where(m => m.By != default).ToList();
        if (moves.Count > 0)
        {
            _commands.Apply(EditLabels.EditPath, TemplateId, t => moves.GroupBy(m => m.By).Aggregate(t, (result, by) =>
                MoveAnchors(t, result, [.. by.Select(m => m.Anchor)], by.Key.X, by.Key.Y)));
            OnChanged();
        }
    }

    private void EditPicked(string label, Func<Template, IReadOnlyCollection<AnchorRef>, Template> edit)
    {
        if (SelectedAnchors is { Count: > 0 } picked)
        {
            _commands.Apply(label, TemplateId, t => edit(t, picked));
            OnChanged();
        }
    }

    public void DeleteSelection()
    {
        if (_pen is { } pen)
        {
            // While drawing, Delete takes back the last point.
            if (pen.Count == 1)
            {
                AbandonPen();
                return;
            }

            RecordPen();
            ShowPen([.. pen.SkipLast(1)]);
            return;
        }

        if (Tool.EditsPoints() && (SelectedAnchors, SelectedLines) is var (anchors, lines) && anchors.Count + lines.Count > 0)
        {
            // As in Illustrator, the lines at a point go with it: the path opens.
            Divide(anchors.Count > 0 ? EditLabels.DeleteAnchor : EditLabels.DeleteLine, t => PathEdits.DeleteParts(t, anchors, lines));
            return;
        }

        var selection = Selection;
        if (selection.Count > 0)
        {
            _commands.DeleteLayers(TemplateId, selection);
            Select([]);
        }
    }

    public void Align(AlignTo edge)
    {
        var card = new RectD(0, 0, Template.Size.Width.Points, Template.Size.Height.Points);
        Act(EditLabels.AlignLayers, t => TemplateEdits.Align(t, Selection, edge, card));
    }

    /// <summary>Flips the selection where it is, about the middle of all of it.</summary>
    public void Flip(ReflectAcross across)
    {
        if (Selection.Count > 0)
        {
            Act(EditLabels.ReflectLayers, t => Reflection.Reflect(t, Selection, across, Reflection.CentreOf(t, Selection)));
        }
    }

    public void Distribute(bool horizontally) => Act(EditLabels.DistributeLayers, t => TemplateEdits.Distribute(t, Selection, horizontally));

    /// <summary>Moves the selection up (positive) or down among its siblings.</summary>
    public void Arrange(int steps) => Act(EditLabels.ArrangeLayers, t => TemplateEdits.Arrange(t, Selection, steps));

    public void Group()
    {
        if (Selection.Count > 0)
        {
            Select([_commands.Group(TemplateId, Selection, _names.Group)]);
        }
    }

    public void Ungroup()
    {
        var groups = Selection.Where(id => Template.FindLayer(id) is GroupLayer).ToList();
        var freed = new List<LayerId>();
        foreach (var id in groups)
        {
            freed.AddRange(((GroupLayer)Template.FindLayer(id)!).Layers.Select(l => l.Id));
            _commands.Ungroup(TemplateId, id);
        }

        if (groups.Count > 0)
        {
            Select(Selection.Concat(freed));
        }
    }

    /// <summary>Gives the selected shapes (and the shapes in selected groups) another fill; null for none.</summary>
    public void SetFill(Paint? fill) => Act(EditLabels.SetFill, t => TemplateEdits.SetFill(t, Selection, fill));

    /// <summary>Gives each selected shape the fill <paramref name="fill"/> makes from it and its current fill (gradients fit each shape).</summary>
    public void SetFill(Func<ShapeLayer, Paint?, Paint?> fill) => Act(EditLabels.SetFill, t => TemplateEdits.SetFill(t, Selection, fill));

    /// <summary>Turns a finish of the selected layers' Finish rows on or off, leaving their others as they are (ADR 0062).</summary>
    public void SetFinish(LayerFinish finish, bool on) => Act(EditLabels.SetFinish, t => ChangeSelected(t, l => l with { Finish = on ? l.Finish | finish : l.Finish & ~finish }));

    /// <summary>Whether the selected layers cover the foil and gloss beneath them, or are ink printed over it.</summary>
    public void LetFinishesThrough(bool through) => Act(EditLabels.LetFinishesThrough, t => ChangeSelected(t, l => l with { LetsFinishesThrough = through }));

    private Template ChangeSelected(Template template, Func<Layer, Layer> change) => Selection.Aggregate(template, (t, id) => t.UpdateLayer(id, change));

    /// <summary>The selected shapes, and the shapes inside selected groups.</summary>
    public IReadOnlyList<ShapeLayer> SelectedShapes => [.. TemplateEdits.Shapes(Template, Selection).Select(id => (ShapeLayer)Template.FindLayer(id)!)];

    /// <summary>Changes the selected shapes' and text frames' outlines; <paramref name="change"/> gets each one's outline, or null for none.</summary>
    public void SetStroke(Func<Stroke?, Stroke?> change) => Act(EditLabels.SetStroke, t => TemplateEdits.SetStroke(t, Selection, change));

    /// <summary>The selected text frames, and those inside selected groups.</summary>
    public IReadOnlyList<TextLayer> SelectedText => [.. TemplateEdits.TextFrames(Template, Selection).Select(id => (TextLayer)Template.FindLayer(id)!)];

    /// <summary>
    /// Changes the selected text frames' style, as one undo step called <paramref name="label"/> (an
    /// <see cref="EditLabels"/> key). A style the template can't take (a weight out of range, say) is refused.
    /// </summary>
    public void SetTextStyle(string label, Func<TextStyle, TextStyle> change, int? paragraph = null) =>
        Act(label, t => TemplateEdits.SetTextStyle(t, Selection, change, paragraph));

    /// <summary>Gives paragraph <paramref name="paragraph"/> of the selected text frames these words.</summary>
    public void SetTextContent(ValueList<TextPart> content, int paragraph = 0) =>
        Act(EditLabels.EditText, t => TemplateEdits.UpdateParagraphs(t, Selection, paragraph, p => p with { Content = content }));

    /// <summary>Changes how the selected text frames fit their paragraphs: down the frame, and shrinking (an <see cref="EditLabels"/> key).</summary>
    public void SetTextFit(string label, Func<TextFit, TextFit> change) => Act(label, t => TemplateEdits.SetTextFit(t, Selection, change));

    /// <summary>
    /// Links paragraph <paramref name="paragraph"/> of the selected text frames to a paragraph style, taking its look; null
    /// unlinks it and keeps the look it has.
    /// </summary>
    public void LinkParagraphStyle(int paragraph, ParagraphStyle? style) =>
        Act(EditLabels.ParagraphStyle, t => TemplateEdits.UpdateParagraphs(t, Selection, paragraph, p => style is null
            ? p with { Linked = null }
            : p with { Linked = style.Id, Style = style.Style }));

    /// <summary>Adds a paragraph after paragraph <paramref name="after"/> of the one selected text frame, in its look.</summary>
    public void AddParagraph(int after, ValueList<TextPart> content)
    {
        if (Selection is [var frame])
        {
            Act(EditLabels.AddParagraph, t => TemplateEdits.AddParagraph(t, frame, after, content));
        }
    }

    /// <summary>Removes paragraph <paramref name="index"/> of the one selected text frame; a frame keeps at least one.</summary>
    public void RemoveParagraph(int index)
    {
        if (Selection is [var frame])
        {
            Act(EditLabels.RemoveParagraph, t => TemplateEdits.RemoveParagraph(t, frame, index));
        }
    }

    /// <summary>Moves paragraph <paramref name="from"/> of the one selected text frame to place <paramref name="to"/>.</summary>
    public void MoveParagraph(int from, int to)
    {
        if (Selection is [var frame])
        {
            Act(EditLabels.MoveParagraph, t => TemplateEdits.MoveParagraph(t, frame, from, to));
        }
    }

    public void SetCornerRadius(Length radius) => Act(EditLabels.CornerRadius, t => TemplateEdits.SetCornerRadius(t, Selection, radius));

    /// <summary>Ctrl+7: the topmost selected shape clips the others.</summary>
    public void MakeClippingMask()
    {
        var selection = Selection;
        LayerId? group = null;
        _commands.Apply(EditLabels.MakeClippingMask, TemplateId, t =>
        {
            var (made, id) = TemplateEdits.MakeClippingMask(t, selection, _names.ClipGroup);
            group = id;
            return made;
        });
        if (group is { } g)
        {
            Select([g]);
        }
    }

    /// <summary>Ctrl+Alt+7: the selected clipping groups stop clipping.</summary>
    public void ReleaseClippingMask()
    {
        var groups = Selection.Where(id => Template.FindLayer(id) is GroupLayer { Clips: true }).ToList();
        if (groups.Count > 0)
        {
            _commands.Apply(EditLabels.ReleaseClippingMask, TemplateId, t => groups.Aggregate(t, TemplateEdits.ReleaseClippingMask));
            OnChanged();
        }
    }

    /// <summary>
    /// Places a project picture (<paramref name="asset"/>, a name in the assets folder) on top of the card at its
    /// natural size, centred, and selects it.
    /// </summary>
    public void PlacePicture(string asset, string name, Length width, Length height)
    {
        ArgumentException.ThrowIfNullOrEmpty(asset);
        var layer = new ImageLayer(LayerId.New(), name, Centred(width, height), 1, true, false, asset, width, height);
        Place(layer);
    }

    /// <summary>
    /// Places a drawing (an SVG file turned into layers, measured from its page's top-left corner, its page
    /// <paramref name="width"/> × <paramref name="height"/>) on top of the card, centred, and selects it.
    /// </summary>
    public void PlaceDrawing(GroupLayer drawing, Length width, Length height)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        Place(drawing with { Transform = Centred(width, height) });
    }

    /// <summary>
    /// Adds a text frame of a standard size showing <paramref name="content"/>, its top-left corner at
    /// <paramref name="at"/> (kept on the card), and selects it: what dropping a card field on an empty part of
    /// the card does.
    /// </summary>
    public LayerId AddText(PointD at, string name, ValueList<TextPart> content)
    {
        var width = Length.Millimetre(40);
        var height = Length.Millimetre(8);
        var x = Math.Clamp(at.X, 0, Math.Max(0, (Template.Size.Width - width).Points));
        var y = Math.Clamp(at.Y, 0, Math.Max(0, (Template.Size.Height - height).Points));
        var layer = new TextLayer(LayerId.New(), name, Transform.At(Length.From(x, LengthUnit.Point), Length.From(y, LengthUnit.Point)), 1, true, false, [new TextParagraph(content, NewShapes.Text)], TextFit.Default, width, height);
        Tool = DesignTool.Select;
        _commands.Apply(EditLabels.AddLayer, TemplateId, t => TemplateEdits.AddInside(t, layer, InsertionParent));
        _selection = [layer.Id];
        OnChanged();
        return layer.Id;
    }

    private Transform Centred(Length width, Length height) =>
        Transform.At((Template.Size.Width - width) / 2, (Template.Size.Height - height) / 2);

    private void Place(Layer layer)
    {
        // Like drawing, placing leaves the selection tool in hand, with the new layer selected.
        Tool = DesignTool.Select;
        _commands.Apply(EditLabels.PlaceGraphic, TemplateId, t => TemplateEdits.AddInside(t, layer, InsertionParent));
        _selection = [layer.Id];
        OnChanged();
    }

    private TemplateChange Begin(string label) => _commands.BeginChange(label, TemplateId);

    private void Act(string label, Func<Template, Template> change)
    {
        if (Selection.Count > 0)
        {
            _commands.Apply(label, TemplateId, change);
            OnChanged();
        }
    }

    private void MoveTo(Drag drag, PointD point, DragKeys keys, double reach)
    {
        var (dx, dy) = (point.X - drag.From.X, point.Y - drag.From.Y);
        if (keys.HasFlag(DragKeys.Shift))
        {
            (dx, dy) = Math.Abs(dx) >= Math.Abs(dy) ? (dx, 0.0) : (0.0, dy);
        }

        var moving = drag.Before;
        var bounds = moving.Select(id => LayerGeometry.CardBounds(drag.Start, id)).Aggregate((a, b) => a.Union(b));
        drag.Lines ??= SnapLines.For(drag.Start, moving, GuidesShown);
        var shifted = keys.HasFlag(DragKeys.Shift);
        var snap = Snap.Moving(bounds with { X = bounds.X + dx, Y = bounds.Y + dy }, drag.Lines, reach, acrossOnly: shifted && dy == 0, downOnly: shifted && dx == 0);

        Guides = snap;
        drag.Change!.Show(t => TemplateEdits.Move(t, moving, dx + snap.Dx, dy + snap.Dy));
        OnChanged();
    }

    private void ResizeTo(Drag drag, PointD point, DragKeys keys, double reach)
    {
        var id = drag.Before[0];
        var layer = drag.Start.FindLayer(id)!;
        var box = LayerGeometry.LocalBounds(layer);
        var fromCard = LayerGeometry.ToCard(drag.Start, id).Invert() ?? Affine.Identity;
        var p = fromCard.Apply(point);
        var (left, top, right, bottom) = (box.X, box.Y, box.Right, box.Bottom);
        var g = drag.Grip;
        if (g is Grip.Left or Grip.TopLeft or Grip.BottomLeft)
        {
            left = p.X;
        }

        if (g is Grip.Right or Grip.TopRight or Grip.BottomRight)
        {
            right = p.X;
        }

        if (g is Grip.Top or Grip.TopLeft or Grip.TopRight)
        {
            top = p.Y;
        }

        if (g is Grip.Bottom or Grip.BottomLeft or Grip.BottomRight)
        {
            bottom = p.Y;
        }

        if (keys.HasFlag(DragKeys.Alt))
        {
            // From the centre: the opposite side mirrors the dragged one.
            var c = box.Centre;
            if (left != box.X) { right = (2 * c.X) - left; }
            if (right != box.Right) { left = (2 * c.X) - right; }
            if (top != box.Y) { bottom = (2 * c.Y) - top; }
            if (bottom != box.Bottom) { top = (2 * c.Y) - bottom; }
        }

        if (keys.HasFlag(DragKeys.Shift) && box.Width > 0 && box.Height > 0 && g is Grip.TopLeft or Grip.TopRight or Grip.BottomLeft or Grip.BottomRight)
        {
            // Keep the proportions, following whichever side moved further.
            var scale = Math.Max((right - left) / box.Width, (bottom - top) / box.Height);
            var (w, h) = (box.Width * scale, box.Height * scale);
            if (g is Grip.TopLeft or Grip.BottomLeft) { left = right - w; } else { right = left + w; }
            if (g is Grip.TopLeft or Grip.TopRight) { top = bottom - h; } else { bottom = top + h; }
        }

        // Smart snapping, for a layer square to the card (not turned or skewed) and without Shift's proportions: the
        // moving sides to lines and layers' edges, or the size to another layer's.
        var toCard = LayerGeometry.ToCard(drag.Start, id);
        Guides = null;
        if (toCard is { M12: 0, M21: 0 } && toCard.M11 > 0 && toCard.M22 > 0 && !keys.HasFlag(DragKeys.Shift))
        {
            drag.Lines ??= SnapLines.For(drag.Start, drag.Before, GuidesShown);
            var onCard = RectD.Around([toCard.Apply(new PointD(left, top)), toCard.Apply(new PointD(right, bottom))]);
            var alt = keys.HasFlag(DragKeys.Alt);
            var movesLeft = left != box.X || (alt && right != box.Right);
            var movesRight = right != box.Right || (alt && left != box.X);
            var movesTop = top != box.Y || (alt && bottom != box.Bottom);
            var movesBottom = bottom != box.Bottom || (alt && top != box.Y);
            var (snapped, shown) = Snap.Resizing(onCard, movesLeft, movesTop, movesRight, movesBottom, drag.Lines, reach);
            var a = fromCard.Apply(new PointD(snapped.X, snapped.Y));
            var b = fromCard.Apply(new PointD(snapped.Right, snapped.Bottom));
            (left, top, right, bottom) = (a.X, a.Y, b.X, b.Y);
            Guides = shown;
        }

        drag.Change!.Show(t => TemplateEdits.Resize(t, id, RectD.FromCorners(left, top, right, bottom)));
        OnChanged();
    }

    private void RotateTo(Drag drag, PointD point, DragKeys keys)
    {
        var pivot = drag.Pivot ??= FrameOf(drag.Start, drag.Before).Centre;
        var angle = (Math.Atan2(point.Y - pivot.Y, point.X - pivot.X) - Math.Atan2(drag.From.Y - pivot.Y, drag.From.X - pivot.X)) * 180 / Math.PI;
        if (keys.HasFlag(DragKeys.Shift))
        {
            angle = Math.Round(angle / 15) * 15;
        }

        drag.Change!.Show(t => TemplateEdits.Rotate(t, drag.Before, angle, pivot));
        OnChanged();
    }

    private void DrawTo(Drag drag, PointD point, DragKeys keys)
    {
        var (dx, dy) = (point.X - drag.From.X, point.Y - drag.From.Y);
        if (keys.HasFlag(DragKeys.Shift))
        {
            var side = Math.Max(Math.Abs(dx), Math.Abs(dy));
            (dx, dy) = (Math.CopySign(side, dx), Math.CopySign(side, dy));
        }

        var box = keys.HasFlag(DragKeys.Alt)
            ? RectD.Around([new(drag.From.X - dx, drag.From.Y - dy), new(drag.From.X + dx, drag.From.Y + dy)])
            : RectD.Around([drag.From, new(drag.From.X + dx, drag.From.Y + dy)]);
        var layer = NewShape(box, drag.NewLayer ?? LayerId.New());
        drag.NewLayer = layer.Id;
        drag.Change!.Show(t => TemplateEdits.AddInside(t, layer, InsertionParent));
        OnChanged();
    }

    private Layer NewShape(RectD box, LayerId id)
    {
        static Length Pt(double v) => Length.From(Math.Max(v, TemplateEdits.MinimumSize), LengthUnit.Point);
        var at = Transform.At(Length.From(box.X, LengthUnit.Point), Length.From(box.Y, LengthUnit.Point));
        return Tool switch
        {
            DesignTool.Ellipse => new EllipseLayer(id, _names.Ellipse, at, 1, true, false, NewShapes.Fill, NewShapes.Stroke, Pt(box.Width), Pt(box.Height)),
            DesignTool.ArtFrame => new ArtFrameLayer(id, _names.ArtFrame, at, 1, true, false, Pt(box.Width), Pt(box.Height)),
            DesignTool.Text => new TextLayer(id, _names.Text, at, 1, true, false, [new TextParagraph([new LiteralText(_names.Text)], NewShapes.Text)], TextFit.Default, Pt(box.Width), Pt(box.Height)),
            _ => new RectangleLayer(id, _names.Rectangle, at, 1, true, false, NewShapes.Fill, NewShapes.Stroke, Pt(box.Width), Pt(box.Height), Length.Zero),
        };
    }

    private static SelectionFrame FrameOf(Template template, IReadOnlyList<LayerId> layers) =>
        layers.Count == 1
            ? new SelectionFrame(LayerGeometry.Corners(template, layers[0]), true)
            : new SelectionFrame(Corners(layers.Select(id => LayerGeometry.CardBounds(template, id)).Aggregate((a, b) => a.Union(b))), false);

    private static PointD[] Corners(RectD r) => [new(r.X, r.Y), new(r.Right, r.Y), new(r.Right, r.Bottom), new(r.X, r.Bottom)];

    // The pen joining the path it is drawing to the end of another open one: one path, in the other's layer (or, when
    // carrying a path on, in that one's), the other's figure taken in.
    private void JoinPen(OpenEnd other)
    {
        var pen = _pen!;
        var continues = _penContinues;
        ClearPen();
        var joined = new AnchorFigure([.. pen, .. other.FromEnd], false);
        if (continues is not null)
        {
            _commands.Apply(EditLabels.JoinPaths, TemplateId, t => PathEdits.RemoveFigure(
                PathEdits.ReplaceFigure(t, continues.Layer, continues.Figure, InLayer(t, continues.Layer, continues.AtStart ? PathEdits.Reverse(joined) : joined)),
                other.Layer,
                other.Figure));
            _selection = [continues.Layer];
        }
        else
        {
            _commands.Apply(EditLabels.JoinPaths, TemplateId, t => PathEdits.ReplaceFigure(t, other.Layer, other.Figure, InLayer(t, other.Layer, joined)));
            _selection = [other.Layer];
        }

        OnChanged();
    }

    // Smart guides for points (the lead, 2026-12-22): a point being placed or dragged lines up across and down with the
    // other points of the paths on the card (and of the path being drawn), or with the ruler guides.
    private (PointD Point, Snap Shown) SnapPoint(PointD point, IReadOnlyCollection<AnchorRef> except, double reach)
    {
        var template = Template;
        var points = Reachable(template).Where(l => l is PathLayer || except.Any(a => a.Layer == l.Id)).SelectMany(path =>
        {
            // With the points of its other side, when it has one.
            var reflections = MirrorOf(template, path.Id)?.Reflections ?? [];
            return OnCard(template, path.Id)!.SelectMany((figure, f) => figure.Anchors
                .Select((a, i) => (Ref: new AnchorRef(path.Id, f, i), a.At))
                .Where(a => !except.Contains(a.Ref))
                .SelectMany(a => reflections.Select(r => r.Apply(a.At)).Prepend(a.At)));
        });
        if (_pen is { } pen)
        {
            points = points.Concat(pen.Where((_, i) => i != (_penAdjusting?.Index ?? (_penClosing ? null : _penDragging))).Select(a => a.At));
        }

        // Points and ruler guides only: the card's own lines would pull points drawn near the trim or safe area.
        var guides = GuidesShown ? template.Guides : [];

        // A symmetrical path's points find its axes too.
        var axes = except.Select(a => a.Layer).Distinct().Select(id => MirrorOf(template, id)).Append(_penMirror ?? (Tool == DesignTool.Pen ? NewPenMirror() : null))
            .OfType<CardMirror>().Select(m => m.Lines).ToList();
        var lines = new SnapLines(
            [.. guides.Where(g => g.Axis == GuideAxis.Vertical).Select(g => g.At.Points), .. axes.SelectMany(l => l.X)],
            [.. guides.Where(g => g.Axis == GuideAxis.Horizontal).Select(g => g.At.Points), .. axes.SelectMany(l => l.Y)]);
        return Snap.Point(point, points, lines, reach);
    }

    // A figure drawn on the card, in a path layer's own space.
    private static AnchorFigure InLayer(Template template, LayerId layer, AnchorFigure onCard)
    {
        var fromCard = LayerGeometry.ToCard(template, layer).Invert() ?? Affine.Identity;
        return onCard with { Anchors = [.. onCard.Anchors.Select(a => a.Map(fromCard.Apply))] };
    }

    // The end of an open figure of a path a click could pick, within reach of the point: the pen carries it on, or
    // joins onto it.
    private OpenEnd? OpenEndAt(PointD point, double reach)
    {
        var template = Template;
        foreach (var layer in LayerGeometry.Pickable(template, Isolated).Reverse().Concat(Selection.Select(template.FindLayer).OfType<Layer>()).OfType<PathLayer>().Distinct())
        {
            var toCard = LayerGeometry.ToCard(template, layer.Id);
            var figures = PathEdits.Anchors(layer.Path);
            for (var f = 0; f < figures.Count; f++)
            {
                if (figures[f].Closed || figures[f].Anchors.Count < 2)
                {
                    continue;
                }

                // An end on the axis of a symmetrical path is no end: the path carries on into its other side.
                var onCard = figures[f].Anchors.Select(a => a.Map(toCard.Apply)).ToList();
                if (Distance(onCard[^1].At, point) <= reach && PathSymmetry.SeamAt(layer.Mirror, figures[f], onCard.Count - 1) is null)
                {
                    return new OpenEnd(layer.Id, f, false, [.. PathEdits.Reverse(new AnchorFigure(onCard, false)).Anchors]);
                }

                if (Distance(onCard[0].At, point) <= reach && PathSymmetry.SeamAt(layer.Mirror, figures[f], 0) is null)
                {
                    return new OpenEnd(layer.Id, f, true, onCard);
                }
            }
        }

        return null;
    }

    // The pen dragging out the handles of the point it has just placed, as Illustrator's: the one ahead follows the
    // pointer and the one behind mirrors it; Shift keeps the handle to 45° steps; Alt (from then on) moves the one ahead
    // alone, for a sharp turn; Space moves the point itself, handles and all.
    private void DragPen(List<Anchor> pen, int index, PointD point, DragKeys keys)
    {
        var anchor = pen[index];
        if (keys.HasFlag(DragKeys.Space))
        {
            var (dx, dy) = (point.X - _penLast.X, point.Y - _penLast.Y);
            pen[index] = anchor.Map(p => new PointD(p.X + dx, p.Y + dy));
            _penLast = point;
            return;
        }

        _penLast = point;
        var at = anchor.At;
        var handle = keys.HasFlag(DragKeys.Shift) ? Constrain45(at, point) : point;
        if (!_penClosing && _penMirror?.AxisUnder(at) is var (axis, place) && (index > 0 || pen.Count == 1))
        {
            // On the axis of a symmetrical path: square to it, so that both sides meet smoothly.
            var seam = _penMirror.Seam(axis, place, pen, at, handle);
            pen[index] = index == 0 ? seam with { In = at } : seam with { Out = at };
            return;
        }

        _penOutOnly |= keys.HasFlag(DragKeys.Alt);
        var opposite = new PointD((2 * at.X) - handle.X, (2 * at.Y) - handle.Y);

        // Closing, Alt shapes only the closing piece: the first point's own handle ahead stays as it was drawn.
        pen[index] = !_penOutOnly ? new Anchor(at, opposite, handle)
            : _penClosing ? new Anchor(at, opposite, _penPast[^1][index].Out)
            : anchor with { Out = handle };
    }

    /// <summary><paramref name="to"/> moved onto the nearest line through <paramref name="from"/> at a multiple of 45°.</summary>
    public static PointD Constrain45(PointD from, PointD to)
    {
        var (dx, dy) = (to.X - from.X, to.Y - from.Y);
        if (dx == 0 && dy == 0)
        {
            return to;
        }

        var angle = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4)) * (Math.PI / 4);
        var (ux, uy) = (Math.Cos(angle), Math.Sin(angle));
        var along = (dx * ux) + (dy * uy);
        return new PointD(from.X + (ux * along), from.Y + (uy * along));
    }

    private static double Distance(PointD a, PointD b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    // Inside the frame's quadrilateral: on the same side of all four edges.
    private static bool Inside(SelectionFrame frame, PointD p)
    {
        var c = frame.Corners;
        var sign = 0;
        for (var i = 0; i < 4; i++)
        {
            var (a, b) = (c[i], c[(i + 1) % 4]);
            var cross = ((b.X - a.X) * (p.Y - a.Y)) - ((b.Y - a.Y) * (p.X - a.X));
            var s = Math.Sign(cross);
            if (s != 0 && sign != 0 && s != sign)
            {
                return false;
            }

            sign = s != 0 ? s : sign;
        }

        return true;
    }

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);

    private enum DragKind
    {
        Marquee,
        Move,
        Resize,
        Rotate,
        Draw,
        Anchor,
        Art,
        Convert,
        Guide,
        Spacing,
        Swap,
        GradientPart,
        GradientDraw,
        Bend,
        Axis,
    }

    /// <summary>An end of an open figure of a path on the card: which, and its anchors on the card, starting from that end.</summary>
    private sealed record OpenEnd(LayerId Layer, int Figure, bool AtStart, IReadOnlyList<Anchor> FromEnd);

    private sealed class Drag(DragKind kind, PointD from, Template start, TemplateChange? change, Grip grip)
    {
        public DragKind Kind { get; } = kind;

        public PointD From { get; } = from;

        public Template Start { get; } = start;

        public TemplateChange? Change { get; } = change;

        public Grip Grip { get; } = grip;

        public IReadOnlyList<LayerId> Before { get; init; } = [];

        public SnapLines? Lines { get; set; }

        public PointD? Pivot { get; set; }

        public LayerId? NewLayer { get; set; }

        public AnchorRef Anchor { get; init; }

        public AnchorPart Part { get; init; }

        /// <summary>For a handle: it moves alone, breaking a smooth point (the Anchor Point tool, or Alt with the pen).</summary>
        public bool Alone { get; init; }

        /// <summary>For bending: how far along the piece that starts at <see cref="Anchor"/> it was taken (0–1).</summary>
        public double Along { get; init; }

        /// <summary>The anchors picked when the drag began: those a direct-selection drag moves, or a Shift box adds to.</summary>
        public IReadOnlyList<AnchorRef> BeforeAnchors { get; init; } = [];

        /// <summary>For smart selection: the spread as the drag began, and which layer's dot was taken.</summary>
        public Spread? Spread { get; init; }

        public int SwapFrom { get; init; }

        /// <summary>For the Gradient tool: the gradient as the drag began, which part was taken, and whether it has moved.</summary>
        public GradientHandles? Gradient { get; init; }

        public GradientPart GradientPart { get; init; }

        public int GradientIndex { get; init; }

        public bool Moved { get; set; }

        /// <summary>For a guide: which, in the template's list (a new one is last), and which way it runs.</summary>
        public int GuideIndex { get; init; }

        public GuideAxis GuideAxis { get; init; }

        /// <summary>For a symmetrical path's axis: which.</summary>
        public MirrorAxes Axis { get; init; }

        /// <summary>For moving art: the card's own edit, not the template's.</summary>
        public Document.Gesture? Gesture { get; init; }

        public CardId ArtCard { get; init; }

        public ArtCrop? ArtStart { get; init; }

        public LayerId Frame { get; init; }
    }
}

/// <summary>How new shapes look (decision K: colours start in CMYK): white with a thin black outline, as in Illustrator.</summary>
public static class NewShapes
{
    public static Paint Fill { get; } = new SolidPaint(new CmykColour(0, 0, 0, 0));

    public static Stroke Stroke { get; } = new(new SolidPaint(new CmykColour(0, 0, 0, 100)), Length.Point(1));

    /// <summary>
    /// A new outline for words in <paramref name="text"/>, seen as sRGB: white around dark ones, black around light ones, so that it
    /// shows at once. Its corners are round: sharp ones grow spikes on letters.
    /// </summary>
    public static Stroke AroundText(RgbColour text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var isDark = (0.2126 * text.R) + (0.7152 * text.G) + (0.0722 * text.B) < 128;
        return new Stroke(new SolidPaint(new CmykColour(0, 0, 0, isDark ? 0 : 100)), Length.Point(1), LineJoin.Round);
    }

    /// <summary>A new text frame's style: the model's default, in print black (decision K: new colours are CMYK).</summary>
    public static TextStyle Text { get; } = TextStyle.Default with { Colour = new CmykColour(0, 0, 0, 100) };
}
