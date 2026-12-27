using System.Globalization;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Evaluation;

/// <summary>Turns a card and its template into a <see cref="DisplayList"/>.</summary>
public static class CardEvaluator
{
    /// <summary>
    /// The display list for <paramref name="card"/>, drawn with the template its set chooses for it, or null
    /// when the set has none.
    /// </summary>
    public static DisplayList? Evaluate(Project project, Card card, ValueFormatter? formatter = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(card);
        var set = project.FindSet(card.Set) ?? throw new ArgumentException($"Set {card.Set} doesn't exist.", nameof(card));
        return set.TemplateFor(card) is { } id && project.FindTemplate(id) is { } template
            ? Evaluate(project, template, card, formatter)
            : null;
    }

    /// <summary>
    /// The display list for <paramref name="card"/>'s back (decision X): drawn with the back of the template its set
    /// chooses for its front, with the same card's fields. Null when the front has no back, or the set no template.
    /// </summary>
    public static DisplayList? EvaluateBack(Project project, Card card, ValueFormatter? formatter = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(card);
        var set = project.FindSet(card.Set) ?? throw new ArgumentException($"Set {card.Set} doesn't exist.", nameof(card));
        return set.TemplateFor(card) is { } id && project.FindTemplate(id) is { } front && project.BackOf(front) is { } back
            ? Evaluate(project, back, card, formatter)
            : null;
    }

    /// <summary>
    /// The display list for <paramref name="card"/> drawn with <paramref name="template"/>, its swatches
    /// taken from <paramref name="project"/>.
    /// </summary>
    public static DisplayList Evaluate(Project project, Template template, Card card, ValueFormatter? formatter = null) =>
        Evaluate(project, template, card, formatter, null);

    /// <summary>
    /// The text rules (ADR 0032) that style something on <paramref name="card"/>, as the panel counts the cards each
    /// touches. None when its set has no template.
    /// </summary>
    public static IReadOnlySet<TextRuleId> MatchedRules(Project project, Card card)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(card);
        var matched = new HashSet<TextRuleId>();
        if (!project.TextRules.IsEmpty && project.FindSet(card.Set)?.TemplateFor(card) is { } id && project.FindTemplate(id) is { } template)
        {
            _ = Evaluate(project, template, card, null, matched);
        }

        return matched;
    }

    private static DisplayList Evaluate(Project project, Template template, Card card, ValueFormatter? formatter, ISet<TextRuleId>? matched)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(card);
        return Draw(ForCard(project, template, card), card, formatter, project.Symbols, project, matched);
    }

    /// <summary>
    /// The template exactly as it is drawn for <paramref name="card"/>: paragraph styles, show conditions, bindings and
    /// variant rules applied, and swatches worked out.
    /// </summary>
    public static Template ForCard(Project project, Template template, Card card)
    {
        ArgumentNullException.ThrowIfNull(project);
        return Adapt(project.ResolveParagraphStyles(template), card, project.Swatches).MapColours(project.Resolve);
    }

    /// <summary>
    /// The display list for <paramref name="card"/> drawn with <paramref name="template"/>. The template must
    /// not use swatches, and fields naming swatches mean nothing; use the overload with the project for one that may.
    /// </summary>
    public static DisplayList Evaluate(Template template, Card card, ValueFormatter? formatter = null) =>
        Draw(Adapt(template, card, []), card, formatter, null, null, null);

    /// <summary>
    /// The template as it looks for this card: layers whose show condition the card doesn't meet hidden, its bindings
    /// applied, then every matching variant rule in order, so a rule wins over both. Fields naming a swatch give one from
    /// <paramref name="swatches"/>.
    /// </summary>
    public static Template Adapt(Template template, Card card, IReadOnlyList<Swatch> swatches)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(card);
        return ApplyRules(BoundValues.Apply(ApplyShowConditions(template, card), card, swatches), card);
    }

    /// <summary>The template with the layers hidden whose show condition <paramref name="card"/> doesn't meet.</summary>
    public static Template ApplyShowConditions(Template template, Card card)
    {
        ArgumentNullException.ThrowIfNull(template);
        var adapted = template;
        foreach (var condition in template.ShowConditions)
        {
            if (!condition.When.Matches(card) && adapted.FindLayer(condition.Layer) is not null)
            {
                adapted = adapted.UpdateLayer(condition.Layer, layer => layer with { Visible = false });
            }
        }

        return adapted;
    }

    private static DisplayList Draw(
        Template adapted, Card card, ValueFormatter? formatter, IReadOnlyList<Symbol>? symbols, Project? glossary, ISet<TextRuleId>? matched)
    {
        var context = new Context(card, formatter ?? ValueFormatters.Plain, symbols)
        {
            Looks = adapted.Looks.IsEmpty ? null : adapted.Looks.ToDictionary(l => l.Layer, l => l.Graph),
            Schema = glossary?.Schema ?? Schema.Empty,
            Light = glossary?.Light ?? GlobalLight.Default,
        };
        var rules = glossary is { TextRules.IsEmpty: false } ? new TextRuleStyler(glossary.TextRules, adapted.Id, glossary.Resolve, matched) : null;
        if (glossary is not null && (!glossary.Keywords.IsEmpty || rules is { IsEmpty: false }))
        {
            // Keywords are styled frame by frame in reading order, top to bottom and then left to right, so a reminder shown
            // "after the first use" follows the first use a player reads (ADR 0031). Text rules follow (ADR 0032).
            var styler = new KeywordStyler(glossary.Keywords, glossary.ReminderStyle, adapted.Reminders, glossary.Resolve, context.FindSymbol);
            var texts = new Dictionary<LayerId, ValueList<ParagraphOp>>();
            foreach (var frame in ShownText(adapted.Layers)
                .Select(t => (Text: t, Bounds: LayerGeometry.CardBounds(adapted, t.Id)))
                .OrderBy(f => Math.Round(f.Bounds.Y, 3))
                .ThenBy(f => Math.Round(f.Bounds.X, 3))
                .Select(f => f.Text))
            {
                texts[frame.Id] = Split([.. Paragraphs(frame, context).Select(p => p with { Content = Styled(p.Content, p.Style.RulesText) })]);
            }

            context = context with { Texts = texts };

            RichText Styled(RichText content, bool rulesText)
            {
                content = styler.Apply(content, rulesText);
                return rulesText && rules is not null ? rules.Apply(content) : content;
            }
        }

        var ops = Draw(adapted.Layers, context);
        return new DisplayList(adapted.Size, adapted.Bleed, ops) { Finishes = ops.Any(o => o.HasFinish) ? new CardFinishes(glossary?.Finishes ?? ProjectFinishes.Default, context.Light) : null };
    }

    // The text frames that show: visible, in groups that are visible.
    private static IEnumerable<TextLayer> ShownText(IEnumerable<Layer> layers) =>
        layers.Where(l => l.Visible).SelectMany(l => l switch
        {
            GroupLayer g => ShownText(g.Layers),
            TextLayer t => [t],
            _ => [],
        });

    /// <summary>
    /// A symbol as text shows it: its picture, or its drawing as drawing steps (ADR 0030).
    /// </summary>
    public static InlineSymbol Inline(Symbol symbol)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        var (asset, drawing) = symbol.Art switch
        {
            PictureArt p => (p.Asset, default(ValueList<DrawOp>)),
            DrawnArt d => ((string?)null, Draw(d.Layers, new Context(new Card(default, default, System.Collections.Immutable.ImmutableDictionary<FieldId, FieldValue>.Empty), ValueFormatters.Plain, null))),
            _ => throw new NotSupportedException($"No way to draw a {symbol.Art.GetType().Name}."),
        };
        return new InlineSymbol(symbol.Name, asset, drawing, symbol.Width, symbol.Height, symbol.Placement, symbol.Scale, symbol.Tint);
    }

    /// <summary>The template as it looks for this card: every matching variant rule applied, in order.</summary>
    public static Template ApplyRules(Template template, Card card)
    {
        ArgumentNullException.ThrowIfNull(template);
        var adapted = template;
        foreach (var rule in template.Rules)
        {
            if (!rule.When.Matches(card))
            {
                continue;
            }

            foreach (var change in rule.Changes)
            {
                if (adapted.FindLayer(change.Layer) is not null)
                {
                    adapted = adapted.UpdateLayer(change.Layer, layer => Apply(layer, change));
                }
            }
        }

        return adapted;
    }

    private static Layer Apply(Layer layer, LayerChange change) => (change, layer) switch
    {
        (ShowLayer s, _) => layer with { Visible = s.Visible },
        (SetOpacity o, _) => layer with { Opacity = o.Opacity },
        (SetFill f, ShapeLayer shape) => shape with { Fill = f.Fill },
        (SetStrokePaint s, _) when LayerOutline.Of(layer) is { } stroke => LayerOutline.With(layer, stroke with { Paint = s.Paint }),
        (SetTextColour c, TextLayer text) => text.WithStyles(s => s with { Colour = c.Colour }),
        (SetFinish f, _) => layer with { Finish = f.Finish },
        _ => layer,
    };

    private static ValueList<DrawOp> Draw(ValueList<Layer> layers, Context context) =>
        [.. layers.Where(l => l.Visible).Select(l => Looked(l, Draw(l, context), context))];

    // The whole of it blends, look and all: the layer inside its look is plain. A layer with a look draws through it, worked out for this card (ADR 0044); one that changes nothing draws as it is.
    // The finishes are the whole layer's too (ADR 0062), whether its look or its Finish row gives them.
    private static DrawOp Looked(Layer layer, DrawOp op, Context context)
    {
        var look = context.Looks?.GetValueOrDefault(layer.Id) is { } graph
            ? LookEngine.Evaluate(graph, new LookContext(context.Card, context.Schema, context.Format) { Light = context.Light, Layer = layer })
            : LookResult.Plain;
        var drawn = look.Effect is { } effect ? new EffectOp(Transform.Identity, 1, [op], effect) { Layer = layer.Id } : op;
        return drawn with { Blend = layer.Blend, Finish = StepFinish.Of(layer, look) };
    }

    private static DrawOp Draw(Layer layer, Context context) => layer switch
    {
        GroupLayer g => Group(g, context),
        ShapeLayer s => Shape(s),
        ImageLayer i => new ImageOp(i.Transform, i.Opacity, i.Asset, i.Width, i.Height, i.Fit) { Scaling = i.Scaling },
        ArtFrameLayer a => Art(a, context.Card),
        TextLayer t => new TextOp(t.Transform, t.Opacity, context.Texts?.GetValueOrDefault(t.Id) ?? Split(Paragraphs(t, context)), t.Fit, t.Width, t.Height, t.Id) { Stroke = t.Stroke is { } line && line.Width > Model.Units.Length.Zero ? line : null },
        _ => throw new NotSupportedException($"No way to draw a {layer.GetType().Name}."),
    };

    // The card's own placement, when its art was moved or scaled by hand, wins over the frame's.
    private static ArtOp Art(ArtFrameLayer frame, Card card) => (card.Art?.Crop is { } crop
        ? new ArtOp(frame.Transform, frame.Opacity, card.Id, frame.Width, frame.Height, ImageFit.Manual, crop.Offset, crop.Scale, frame.Id)
        : new ArtOp(frame.Transform, frame.Opacity, card.Id, frame.Width, frame.Height, frame.Fit, frame.Offset, frame.Scale, frame.Id)) with { Scaling = frame.Scaling };

    private static GroupOp Group(GroupLayer group, Context context)
    {
        var children = Draw(group.Layers, context);
        // A clipping group clips to its first child even when that child is hidden: hiding the mask's
        // paint shouldn't reveal everything it hides.
        var clip = group.Clips && group.Layers.Count > 0 && group.Layers[0] is ShapeLayer mask ? Shape(mask) : null;
        return new GroupOp(group.Transform, group.Opacity, children, clip);
    }

    private static ShapeOp Shape(ShapeLayer shape) => new(shape.Transform, shape.Opacity, OutlineOf(shape), shape.Fill, shape.Stroke);

    private static Outline OutlineOf(ShapeLayer shape) => shape switch
    {
        RectangleLayer r => new RectangleOutline(r.Width, r.Height, r.CornerRadius),
        EllipseLayer e => new EllipseOutline(e.Width, e.Height),
        PathLayer p => new PathOutline(p.Outline),
        _ => throw new NotSupportedException($"No outline for a {shape.GetType().Name}."),
    };

    /// <summary>
    /// The paragraphs that show on this card (ADR 0029): a paragraph whose fields are all empty disappears, with its
    /// divider, so an empty flavour text leaves no gap. A paragraph of fixed words only always shows.
    /// </summary>
    private static ValueList<ParagraphOp> Paragraphs(TextLayer text, Context context) =>
        [.. ShownParagraphs(text, context.Card).Select(i => new ParagraphOp(Text(text.Paragraphs[i].Content, context), text.Paragraphs[i].Style))];

    /// <summary>
    /// The frame's paragraphs split where a field's value starts a new paragraph or a bullet (decision S, ADR 0035), each
    /// piece in its frame paragraph's style. Kept apart until now so keywords and text rules see a paragraph whole.
    /// </summary>
    private static ValueList<ParagraphOp> Split(ValueList<ParagraphOp> paragraphs)
    {
        if (!paragraphs.Any(p => p.Content.Runs.Any(r => r.Mark is not null)))
        {
            return paragraphs;
        }

        var split = new List<ParagraphOp>();
        foreach (var paragraph in paragraphs)
        {
            var runs = new List<TextRun>();
            var (bulleted, continues) = (false, false);
            foreach (var run in paragraph.Content.Runs)
            {
                if (run.Mark is not { } mark)
                {
                    runs.Add(run);
                    continue;
                }

                // A bullet first in the value leaves nothing before it.
                if (runs.Count > 0 || continues || bulleted)
                {
                    split.Add(paragraph with { Content = new RichText([.. runs]), Continues = continues, Bulleted = bulleted });
                    continues = true;
                }

                runs.Clear();
                bulleted = mark == ParagraphMark.Bullet;
            }

            split.Add(paragraph with { Content = new RichText([.. runs]), Continues = continues, Bulleted = bulleted });
        }

        return [.. split];
    }

    /// <summary>
    /// Which of the frame's paragraphs show on <paramref name="card"/>, by their place in the frame: those with no field,
    /// and those with a field that isn't empty (ADR 0029). The n-th paragraph drawn is the n-th of these.
    /// </summary>
    public static IReadOnlyList<int> ShownParagraphs(TextLayer text, Card card)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(card);
        return
        [
            .. text.Paragraphs
                .Select((p, i) => (p, i))
                .Where(x => !x.p.Content.OfType<FieldText>().Any() || x.p.Content.OfType<FieldText>().Any(f => !IsEmpty(card.Get(f.Field))))
                .Select(x => x.i),
        ];
    }

    private static bool IsEmpty(FieldValue? value) => value switch
    {
        null => true,
        TextValue t => string.IsNullOrWhiteSpace(t.Text),
        MultiChoiceValue m => m.Choices.IsEmpty,
        _ => false,
    };

    /// <summary>
    /// A paragraph's words: the template's own words as typed, and each field's value. In both, <c>{Name}</c> shows a
    /// symbol of the project's (ADR 0030). A text field's value is read as
    /// Markdown (decision N, ADR 0028); other values (numbers, choices, yes or no) are shown as they read.
    /// </summary>
    private static RichText Text(ValueList<TextPart> parts, Context context)
    {
        var runs = new List<TextRun>();
        foreach (var part in parts)
        {
            switch (part)
            {
                case LiteralText l:
                    foreach (var run in CardMarkdown.Plain(l.Text, context.FindSymbol))
                    {
                        Append(runs, run);
                    }

                    break;
                case FieldText f when context.Card.Get(f.Field) is TextValue value:
                    foreach (var run in CardMarkdown.Read(context.Format(value), context.FindSymbol))
                    {
                        Append(runs, run);
                    }

                    break;
                case FieldText f when context.Card.Get(f.Field) is { } value:
                    Append(runs, new TextRun(context.Format(value), Emphasis.None));
                    break;
                case FieldText:
                    break;
                default:
                    throw new NotSupportedException($"No text for a {part.GetType().Name}.");
            }
        }

        return new RichText([.. runs]);
    }

    private static void Append(List<TextRun> runs, TextRun run) => TextRun.Append(runs, run);

    private sealed record Context(Card Card, ValueFormatter Format, IReadOnlyList<Symbol>? Symbols)
    {
        /// <summary>Layers' looks (ADR 0044); null when the template has none.</summary>
        public IReadOnlyDictionary<LayerId, LookGraph>? Looks { get; init; }

        /// <summary>The fields a look's card-field nodes read.</summary>
        public Schema Schema { get; init; } = Schema.Empty;

        /// <summary>The project's light, for looks' light nodes.</summary>
        public GlobalLight Light { get; init; } = GlobalLight.Default;

        /// <summary>The paragraphs of text frames already set, with their keywords styled; null when there are no keywords.</summary>
        public IReadOnlyDictionary<LayerId, ValueList<ParagraphOp>>? Texts { get; init; }

        /// <summary>The symbol <c>{name}</c> shows, whatever its capitals; null for none, or for braces as text when there are no symbols.</summary>
        public Func<string, InlineSymbol?>? FindSymbol => Symbols is null ? null : name =>
            Symbols.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) is { } symbol ? Inline(symbol) : null;
    }
}

/// <summary>How a field's value reads inside card text.</summary>
public delegate string ValueFormatter(FieldValue value);

/// <summary>Ready-made ways to write field values into card text.</summary>
public static class ValueFormatters
{
    /// <summary>
    /// Values as typed: numbers without trailing zeros ("2.5"), several choices joined with ", ", yes/no
    /// as "Yes" or "No". The app may pass its own, e.g. to translate yes and no.
    /// </summary>
    public static ValueFormatter Plain { get; } = value => value switch
    {
        TextValue t => t.Text,
        NumberValue n => WithoutTrailingZeros(n.Number).ToString(CultureInfo.InvariantCulture),
        PlaceholderValue p => p.Text,
        ChoiceValue c => c.Choice,
        MultiChoiceValue m => string.Join(", ", m.Choices),
        YesNoValue y => y.Value ? "Yes" : "No",
        _ => value.ToString() ?? string.Empty,
    };

    // 2.50 → 2.5: dividing by a 1 with the most decimal places decimal allows drops the zeros it keeps.
    private static decimal WithoutTrailingZeros(decimal value) => value / 1.0000000000000000000000000000m;
}
