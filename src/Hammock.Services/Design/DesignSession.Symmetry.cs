using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Editing;

namespace Hammock.Services.Design;

/// <summary>An axis of a selected symmetrical path, for the canvas: a line on the card, taken hold of at <see cref="From"/>.</summary>
public readonly record struct SymmetryLine(LayerId Layer, MirrorAxes Axis, PointD From, PointD To);

/// <summary>
/// Symmetrical paths (ADR 0055). A path holds one side; the tools that edit points work on its other side too, by reflecting
/// the pointer onto the side that is there for as long as the button is down.
/// </summary>
public sealed partial class DesignSession
{
    // Between the pointer and the side of the path it works on, while a press is on the other side.
    private Affine? _through;
    private MirrorAxes _penSymmetry;

    // The symmetry of the path in the pen's hand, and where its layer is on the card.
    private CardMirror? _penMirror;

    private sealed record CardMirror(PathMirror Mirror, Affine ToCard)
    {
        private readonly Affine _fromCard = ToCard.Invert() ?? Affine.Identity;

        /// <summary>The reflections, on the card.</summary>
        public IReadOnlyList<Affine> Reflections => [.. PathSymmetry.Reflections(Mirror).Select(OnCard)];

        public AnchorFigure InLayer(IEnumerable<Anchor> onCard) => new([.. onCard.Select(a => a.Map(_fromCard.Apply))], false);

        /// <summary>The reflection that brings a point to the side <paramref name="drawn"/> is on, or null when it is there.</summary>
        public Affine? Fold(IReadOnlyList<Anchor> drawn, PointD point)
        {
            Affine? fold = null;
            var at = _fromCard.Apply(point);
            foreach (var (axis, place) in PathSymmetry.AxesOf(Mirror))
            {
                var side = PathSymmetry.SideOf([InLayer(drawn)], axis, place);
                var off = (axis == MirrorAxes.LeftRight ? at.X : at.Y) - place;
                if (side != 0 && Math.Sign(off) == -side)
                {
                    var about = PathSymmetry.About(axis, place);
                    fold = fold is { } first ? first.Then(about) : about;
                }
            }

            return fold is { } inLayer ? OnCard(inLayer) : null;
        }

        /// <summary>The point on the card, moved onto any axis it is over (from the side of <paramref name="drawn"/>).</summary>
        public PointD Kept(IReadOnlyList<Anchor> drawn, PointD point)
        {
            var at = _fromCard.Apply(point);
            foreach (var (axis, place) in PathSymmetry.AxesOf(Mirror))
            {
                var side = PathSymmetry.SideOf([InLayer(drawn)], axis, place);
                var off = (axis == MirrorAxes.LeftRight ? at.X : at.Y) - place;
                if (side != 0 && Math.Sign(off) == -side)
                {
                    at = axis == MirrorAxes.LeftRight ? at with { X = place } : at with { Y = place };
                }
            }

            return ToCard.Apply(at);
        }

        /// <summary>The axis the point is on, or null.</summary>
        public (MirrorAxes Axis, double At)? AxisUnder(PointD point) =>
            PathSymmetry.SeamAt(Mirror, new AnchorFigure([Anchor.Corner(_fromCard.Apply(point))], false), 0);

        /// <summary>
        /// The end of a path on an axis, with its handles pulled to <paramref name="handle"/>: square to the axis, into the side the path is on.
        /// </summary>
        public Anchor Seam(MirrorAxes axis, double place, IReadOnlyList<Anchor> drawn, PointD at, PointD handle)
        {
            var (seam, to) = (_fromCard.Apply(at), _fromCard.Apply(handle));
            var side = PathSymmetry.SideOf([InLayer(drawn)], axis, place);
            var pulled = axis == MirrorAxes.LeftRight ? to.X - seam.X : to.Y - seam.Y;
            pulled = side == 0 ? pulled : Math.Abs(pulled) * side;
            var inward = ToCard.Apply(axis == MirrorAxes.LeftRight ? seam with { X = seam.X + pulled } : seam with { Y = seam.Y + pulled });
            return new Anchor(at, inward, inward);
        }

        /// <summary>The axes as lines points can snap to, where they are level or upright on the card.</summary>
        public SnapLines Lines
        {
            get
            {
                var (xs, ys) = (new List<double>(), new List<double>());
                foreach (var (axis, place) in PathSymmetry.AxesOf(Mirror))
                {
                    var (a, b) = axis == MirrorAxes.LeftRight ? (new PointD(place, 0), new PointD(place, 1)) : (new PointD(0, place), new PointD(1, place));
                    (a, b) = (ToCard.Apply(a), ToCard.Apply(b));
                    if (Math.Abs(a.X - b.X) < 1e-6)
                    {
                        xs.Add(a.X);
                    }
                    else if (Math.Abs(a.Y - b.Y) < 1e-6)
                    {
                        ys.Add(a.Y);
                    }
                }

                return new SnapLines(xs, ys);
            }
        }

        private Affine OnCard(Affine inLayer) => _fromCard.Then(inLayer).Then(ToCard);
    }

    private static CardMirror? MirrorOf(Template template, LayerId layer) =>
        template.FindLayer(layer) is PathLayer { Mirror: { } mirror } ? new CardMirror(mirror, LayerGeometry.ToCard(template, layer)) : null;

    /// <summary>
    /// The symmetry the pen gives a new path, about the middle of the card. Changing it while a path is being drawn changes that
    /// one too: points already on the other side come over to the side it began on.
    /// </summary>
    public MirrorAxes PenSymmetry
    {
        get => _penSymmetry;
        set
        {
            if (_penSymmetry == value)
            {
                return;
            }

            _penSymmetry = value;
            if (_pen is { } pen && _penContinues is null)
            {
                _penMirror = NewPenMirror();
                if (_penMirror is { } mirror)
                {
                    RecordPen();
                    var began = pen.Take(1).ToList();
                    _pen = [.. pen.Select(a => mirror.Fold(began, a.At) is { } fold ? a.Map(fold.Apply) : a)];
                }
            }

            OnChanged();
        }
    }

    /// <summary>Whether the pen would draw, or is drawing, a symmetrical path.</summary>
    public bool PenIsSymmetrical => Tool == DesignTool.Pen && (_pen is null ? _penSymmetry != MirrorAxes.None : _penMirror is not null);

    /// <summary>The axes the pen draws about, across the whole card.</summary>
    public IReadOnlyList<(PointD From, PointD To)> PenAxes
    {
        get
        {
            if (!PenIsSymmetrical || (_penMirror ?? NewPenMirror()) is not { } mirror)
            {
                return [];
            }

            var (w, h) = (Template.Size.Width.Points, Template.Size.Height.Points);
            return [.. mirror.Lines.X.Select(x => (new PointD(x, 0), new PointD(x, h))), .. mirror.Lines.Y.Select(y => (new PointD(0, y), new PointD(w, y)))];
        }
    }

    /// <summary>The reflections, on the card, that show the other side of the path being drawn; none when it has no symmetry.</summary>
    public IReadOnlyList<Affine> PenReflections => _pen is null || _penMirror is null ? [] : _penMirror.Reflections;

    private CardMirror? NewPenMirror()
    {
        var size = Template.Size;
        return _penSymmetry == MirrorAxes.None
            ? null
            : new CardMirror(
                new PathMirror(
                    _penSymmetry.HasFlag(MirrorAxes.LeftRight) ? size.Width / 2 : null,
                    _penSymmetry.HasFlag(MirrorAxes.TopBottom) ? size.Height / 2 : null),
                Affine.Identity);
    }

    /// <summary>The reflections, on the card, of the selected symmetrical paths whose points show: where the points of their other sides are.</summary>
    public IReadOnlyList<(LayerId Layer, Affine Reflection)> EditableReflections
    {
        get
        {
            var template = Template;
            return [.. EditablePaths.SelectMany(p => MirrorOf(template, p.Layer)?.Reflections.Select(r => (p.Layer, r)) ?? [])];
        }
    }

    // What of the selected paths is at a point, the finest first: a handle (3), a point (2), a line (1), nothing (0).
    private int PartRank(PointD point, double reach, LayerId? only = null)
    {
        if (ShownHandles.Any(h => (only is null || h.Anchor.Layer == only) && Distance(h.At, point) <= reach))
        {
            return 3;
        }

        var rank = 0;
        foreach (var (layer, figures) in PointedAt().Where(p => only is null || p.Layer == only))
        {
            rank = Math.Max(rank, AnchorAt(layer, figures, point, reach) is not null ? 2 : PathEdits.SegmentAt(figures, point, reach) is not null ? 1 : 0);
        }

        return rank == 0 && Tool == DesignTool.Pen && OpenEndAt(point, reach) is { } end && (only is null || end.Layer == only) ? 2 : rank;
    }

    // The paths whose points a press could take: the selected ones, and with the tools under the pen, any.
    private IEnumerable<(LayerId Layer, IReadOnlyList<AnchorFigure> Figures)> PointedAt()
    {
        var selected = EditablePaths;
        if (Tool is DesignTool.DirectSelect or DesignTool.Pen)
        {
            return selected;
        }

        var template = Template;
        return selected.Concat(Reachable(template).Where(l => !selected.Any(s => s.Layer == l.Id)).Select(l => (l.Id, OnCard(template, l.Id)!)));
    }

    // Where the pointer is on the other side of a symmetrical path: the reflection to the side the path holds.
    private Affine? ThroughAt(PointD point, DragKeys keys, double reach)
    {
        if (_pen is { } pen)
        {
            return _penMirror is null || (keys.HasFlag(DragKeys.Ctrl) && PenPartAt(pen, point, reach) is not null) ? null : _penMirror.Fold(pen, point);
        }

        if (!Tool.EditsPoints())
        {
            return null;
        }

        var template = Template;
        var layers = Tool is DesignTool.DirectSelect
            ? EditablePaths.Select(p => p.Layer)
            : Reachable(template).Select(l => l.Id);
        var mirrors = layers.Select(id => (Id: id, Mirror: MirrorOf(template, id))).Where(m => m.Mirror is not null).ToList();
        if (mirrors.Count == 0)
        {
            return null;
        }

        var best = PartRank(point, reach);
        Affine? through = null;
        foreach (var (id, mirror) in mirrors)
        {
            foreach (var reflection in mirror!.Reflections)
            {
                if (PartRank(reflection.Apply(point), reach, id) is var rank && rank > best)
                {
                    (best, through) = (rank, reflection);
                }
            }
        }

        return through;
    }

    // Guides worked out on one side, shown where the pointer is.
    private static Snap? Reflected(Snap? shown, Affine through)
    {
        if (shown is null)
        {
            return null;
        }

        var straight = Math.Abs(through.M12) < 1e-9 && Math.Abs(through.M21) < 1e-9;
        Measure Map(Measure m) => new(through.Apply(m.From), through.Apply(m.To));
        return shown with
        {
            LineX = straight && shown.LineX is { } x ? through.Apply(new PointD(x, 0)).X : null,
            LineY = straight && shown.LineY is { } y ? through.Apply(new PointD(0, y)).Y : null,
            Measures = [.. shown.Measures.Select(Map)],
            Links = [.. shown.Links.Select(Map)],
        };
    }

    /// <summary>Whether any selected layer can be symmetrical: a path, rectangle or ellipse, in a group or not.</summary>
    public bool CanBeSymmetrical => TemplateEdits.Shapes(Template, Selection).Any();

    /// <summary>The symmetry of the selected shapes; null when they differ, or there are none.</summary>
    public MirrorAxes? Symmetry
    {
        get
        {
            var each = SelectedShapes.Select(l => l is PathLayer { Mirror: { } mirror } ? mirror.Axes : MirrorAxes.None).Distinct().ToList();
            return each.Count == 1 ? each[0] : null;
        }
    }

    /// <summary>
    /// Makes the selected shapes symmetrical, or not. A new axis goes through the middle of the card, or of the shape when that is turned
    /// so that the card's isn't one of its own. A shape across the axis keeps the side that reaches furthest; one beside it gets a
    /// twin. Without symmetry, what showed stays as ordinary points. Rectangles and ellipses become paths.
    /// </summary>
    public void SetSymmetry(MirrorAxes axes)
    {
        var shapes = TemplateEdits.Shapes(Template, Selection).ToList();
        if (shapes.Count == 0 || Symmetry == axes)
        {
            return;
        }

        (_anchors, _lines) = ([], []);
        Act(EditLabels.EditSymmetry, t => shapes.Aggregate(t, (result, id) => Symmetrical(result, id, axes)));
    }

    /// <summary>
    /// Turns symmetry on, left to right, or off: with the pen, for the paths it draws; otherwise for the selected shapes, or with none
    /// selected by taking up the pen to draw some.
    /// </summary>
    public void ToggleSymmetry()
    {
        if (Tool == DesignTool.Pen)
        {
            PenSymmetry = PenSymmetry == MirrorAxes.None ? MirrorAxes.LeftRight : MirrorAxes.None;
        }
        else if (CanBeSymmetrical)
        {
            SetSymmetry(Symmetry is MirrorAxes.None or null ? MirrorAxes.LeftRight : MirrorAxes.None);
        }
        else
        {
            Tool = DesignTool.Pen;
            PenSymmetry = PenSymmetry == MirrorAxes.None ? MirrorAxes.LeftRight : PenSymmetry;
        }
    }

    private static Template Symmetrical(Template template, LayerId id, MirrorAxes axes)
    {
        var path = template.FindLayer(id) switch
        {
            PathLayer p => p,
            { } shape when axes != MirrorAxes.None => PathEdits.ToPathLayer(shape),
            _ => null,
        };
        if (path is null)
        {
            return template;
        }

        // In the layer's own space, the middle of the card; or of the shape, when the layer is turned.
        var toCard = LayerGeometry.ToCard(template, id);
        var middle = IsStraight(toCard) && toCard.Invert() is { } fromCard
            ? fromCard.Apply(new PointD(template.Size.Width.Points / 2, template.Size.Height.Points / 2))
            : LayerGeometry.LocalBounds(path).Centre;
        var mirror = axes == MirrorAxes.None ? null : new PathMirror(
            axes.HasFlag(MirrorAxes.LeftRight) ? path.Mirror?.X ?? Length.From(middle.X, LengthUnit.Point) : null,
            axes.HasFlag(MirrorAxes.TopBottom) ? path.Mirror?.Y ?? Length.From(middle.Y, LengthUnit.Point) : null);
        return template.UpdateLayer(id, _ => PathSymmetry.WithMirror(path, mirror));
    }

    private static bool IsStraight(Affine m) => Math.Abs(m.M12) < 1e-9 && Math.Abs(m.M21) < 1e-9;

    /// <summary>Where the axes of the one selected symmetrical path are on the card, in points; null for one it hasn't, or that isn't level or upright there.</summary>
    public (double? X, double? Y) SymmetryPlace
    {
        get
        {
            var lines = Selection.Count == 1 ? MirrorOf(Template, Selection[0])?.Lines : null;
            return (lines?.X.Select(x => (double?)x).FirstOrDefault(), lines?.Y.Select(y => (double?)y).FirstOrDefault());
        }
    }

    /// <summary>Moves an axis of the selected symmetrical path to a place on the card, in points; points on it go with it.</summary>
    public void PlaceSymmetry(MirrorAxes axis, double to)
    {
        if (Selection is [var id] && MirrorOf(Template, id) is not null)
        {
            Act(EditLabels.EditSymmetry, t => MoveAxis(t, id, axis, new PointD(to, to)));
        }
    }

    private static Template MoveAxis(Template template, LayerId id, MirrorAxes axis, PointD onCard)
    {
        var at = (LayerGeometry.ToCard(template, id).Invert() ?? Affine.Identity).Apply(onCard);
        return template.UpdateLayer(id, l => PathSymmetry.MoveAxis((PathLayer)l, axis, axis == MirrorAxes.LeftRight ? at.X : at.Y));
    }

    /// <summary>
    /// Puts the symmetry of the selected paths about the middle of the card: one that meets its reflection moves there whole,
    /// and one beside its axis stays, its twin moving.
    /// </summary>
    public void CentreSymmetryOnCard() => EachSymmetrical((template, path) =>
    {
        var toCard = LayerGeometry.ToCard(template, path.Id);
        if (!IsStraight(toCard) || toCard.Invert() is not { } fromCard)
        {
            return template;
        }

        var middle = new PointD(template.Size.Width.Points / 2, template.Size.Height.Points / 2);
        foreach (var (axis, at) in PathSymmetry.AxesOf(path.Mirror))
        {
            var now = toCard.Apply(new PointD(at, at));
            var by = axis == MirrorAxes.LeftRight ? new PointD(middle.X - now.X, 0) : new PointD(0, middle.Y - now.Y);
            template = Meets(path, axis, at)
                ? TemplateEdits.Move(template, [path.Id], by.X, by.Y)
                : template.UpdateLayer(path.Id, l => ((PathLayer)l) with
                {
                    Mirror = axis == MirrorAxes.LeftRight
                        ? ((PathLayer)l).Mirror! with { X = Length.From(fromCard.Apply(middle).X, LengthUnit.Point) }
                        : ((PathLayer)l).Mirror! with { Y = Length.From(fromCard.Apply(middle).Y, LengthUnit.Point) },
                });
        }

        return template;
    });

    /// <summary>
    /// Puts the symmetry of the selected paths about their own middle: one beside its axis is cut in half there, and loses its twin.
    /// One that already meets its reflection is about its middle.
    /// </summary>
    public void CentreSymmetryOnShape() => EachSymmetrical((template, path) =>
    {
        foreach (var (axis, at) in PathSymmetry.AxesOf(path.Mirror).ToList())
        {
            if (Meets(path, axis, at))
            {
                continue;
            }

            // The twin goes; what is left is halved about its middle.
            var middle = LayerGeometry.LocalBounds(path with { Mirror = null }).Centre;
            var without = path.Mirror! with { X = axis == MirrorAxes.LeftRight ? null : path.Mirror!.X, Y = axis == MirrorAxes.TopBottom ? null : path.Mirror!.Y };
            path = PathSymmetry.WithMirror(path with { Mirror = without }, axis == MirrorAxes.LeftRight
                ? without with { X = Length.From(middle.X, LengthUnit.Point) }
                : without with { Y = Length.From(middle.Y, LengthUnit.Point) });
        }

        return template.UpdateLayer(path.Id, _ => path);
    });

    /// <summary>Whether a selected symmetrical path lies beside an axis, so that it could be made symmetrical about its own middle instead.</summary>
    public bool CanCentreSymmetryOnShape => SelectedShapes.OfType<PathLayer>().Any(p => PathSymmetry.AxesOf(p.Mirror).Any(a => !Meets(p, a.Axis, a.At)));

    // Whether a path has an end on an axis, where it meets its reflection.
    private static bool Meets(PathLayer path, MirrorAxes axis, double at) =>
        PathEdits.Anchors(path.Path).Any(f => PathSymmetry.IsSeam(f, 0, axis, at) || PathSymmetry.IsSeam(f, f.Anchors.Count - 1, axis, at));

    private void EachSymmetrical(Func<Template, PathLayer, Template> edit)
    {
        var paths = SelectedShapes.OfType<PathLayer>().Where(p => p.Mirror is not null).Select(p => p.Id).ToList();
        if (paths.Count > 0)
        {
            (_anchors, _lines) = ([], []);
            Act(EditLabels.EditSymmetry, t => paths.Aggregate(t, (result, id) => edit(result, (PathLayer)result.FindLayer(id)!)));
        }
    }

    /// <summary>
    /// The axes of the selected symmetrical paths while their points show, each reaching a little beyond its shape, by
    /// <paramref name="reach"/>; direct selection moves one by its near end.
    /// </summary>
    public IReadOnlyList<SymmetryLine> SymmetryLines(double reach)
    {
        var template = Template;
        var lines = new List<SymmetryLine>();
        foreach (var (id, _) in EditablePaths)
        {
            if (template.FindLayer(id) is not PathLayer { Mirror: { } mirror } path)
            {
                continue;
            }

            var toCard = LayerGeometry.ToCard(template, id);
            var box = LayerGeometry.LocalBounds(path);
            foreach (var (axis, at) in PathSymmetry.AxesOf(mirror))
            {
                var (a, b) = axis == MirrorAxes.LeftRight
                    ? (toCard.Apply(new PointD(at, box.Y)), toCard.Apply(new PointD(at, box.Bottom)))
                    : (toCard.Apply(new PointD(box.X, at)), toCard.Apply(new PointD(box.Right, at)));
                var length = Distance(a, b);
                var beyond = length > 0
                    ? new PointD((b.X - a.X) / length * reach * 5, (b.Y - a.Y) / length * reach * 5)
                    : axis == MirrorAxes.LeftRight ? new PointD(0, reach * 5) : new PointD(reach * 5, 0);
                lines.Add(new SymmetryLine(id, axis, a - beyond, b + beyond));
            }
        }

        return lines;
    }

    /// <summary>The axis direct selection would move from a point, by its end.</summary>
    public SymmetryLine? SymmetryLineAt(PointD point, double reach) =>
        Tool != DesignTool.DirectSelect ? null
            : SymmetryLines(reach).Where(l => Distance(l.From, point) <= reach * 1.5).Cast<SymmetryLine?>().FirstOrDefault();

    // An axis following the pointer, snapping to the card's middle, the guides and the other layers.
    private void DragAxis(Drag drag, PointD point, DragKeys keys, double reach)
    {
        Guides = null;
        if (!keys.HasFlag(DragKeys.Shift) && IsStraight(LayerGeometry.ToCard(drag.Start, drag.Anchor.Layer)))
        {
            drag.Lines ??= SnapLines.For(drag.Start, [drag.Anchor.Layer], GuidesShown);
            var upright = drag.Axis == MirrorAxes.LeftRight;
            var at = upright ? point.X : point.Y;
            if ((upright ? drag.Lines.X : drag.Lines.Y).Select(l => (double?)l).MinBy(l => Math.Abs(l!.Value - at)) is { } near && Math.Abs(near - at) <= reach)
            {
                point = upright ? point with { X = near } : point with { Y = near };
                Guides = new Snap(0, 0, upright ? near : null, upright ? null : near);
            }
        }

        drag.Change!.Show(t => MoveAxis(t, drag.Anchor.Layer, drag.Axis, point));
        OnChanged();
    }

    // Join on symmetrical paths: an open end is taken straight to the axis, where it meets its reflection. Null when none is.
    private static Template? JoinedToReflection(Template template, LayerId id)
    {
        var path = (PathLayer)template.FindLayer(id)!;
        var figures = PathEdits.Anchors(path.Path);
        for (var f = 0; f < figures.Count; f++)
        {
            var figure = figures[f];
            if (figure.Closed || figure.Anchors.Count < 2)
            {
                continue;
            }

            // The end nearest an axis, of those that aren't on one.
            var ends = new[] { 0, figure.Anchors.Count - 1 }.Where(i => PathSymmetry.SeamAt(path.Mirror, figure, i) is null)
                .SelectMany(i => PathSymmetry.AxesOf(path.Mirror).Select(a => (Index: i, a.Axis, a.At,
                    Off: Math.Abs((a.Axis == MirrorAxes.LeftRight ? figure.Anchors[i].At.X : figure.Anchors[i].At.Y) - a.At))))
                .ToList();

            // With both axes, the one its other end isn't on, so that the quarter closes.
            var taken = PathSymmetry.SeamAt(path.Mirror, figure, 0) ?? PathSymmetry.SeamAt(path.Mirror, figure, figure.Anchors.Count - 1);
            if (ends.Where(e => ends.Count == 1 || taken is null || e.Axis != taken.Value.Axis).OrderBy(e => e.Off).Cast<(int Index, MirrorAxes Axis, double At, double Off)?>().FirstOrDefault() is { } end)
            {
                return PathEdits.ReplaceFigure(template, id, f, PathSymmetry.Reseamed(figure, end.Index == 0, end.Axis, end.At));
            }
        }

        return null;
    }
}
