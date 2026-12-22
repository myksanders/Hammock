using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Design;

namespace Hammock.Services.Editing;

/// <summary>
/// The project's symbol library (ADR 0030): named pictures and drawings that card text shows where it says
/// <c>{Name}</c>. Each change is one undoable edit.
/// </summary>
public sealed class SymbolCommands(Document document)
{
    public Document Document { get; } = document ?? throw new ArgumentNullException(nameof(document));

    private Project Current => Document.Current;

    /// <summary>
    /// A free symbol name made from <paramref name="wanted"/> (a file's name, say): without braces or line breaks, and
    /// with a number after it when a symbol already has it, whatever the capitals.
    /// </summary>
    public string FreeName(string wanted)
    {
        ArgumentNullException.ThrowIfNull(wanted);
        var cleaned = string.Join(' ', wanted.Split(['{', '}', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (cleaned.Length == 0)
        {
            cleaned = "Symbol";
        }

        var taken = Current.Symbols.Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!taken.Contains(cleaned))
        {
            return cleaned;
        }

        for (var n = 2; ; n++)
        {
            var name = $"{cleaned} {n}";
            if (!taken.Contains(name))
            {
                return name;
            }
        }
    }

    /// <summary>Adds a symbol showing a project picture (<paramref name="asset"/>, a name in the assets folder) at its natural size.</summary>
    public SymbolId AddPicture(string asset, string name, Length width, Length height)
    {
        ArgumentException.ThrowIfNullOrEmpty(asset);
        return Add(Symbol.Create(FreeName(name), new PictureArt(asset), width, height));
    }

    /// <summary>
    /// Adds a symbol showing a drawing: an SVG file turned into layers, measured from its page's top-left corner, its page
    /// <paramref name="width"/> × <paramref name="height"/>.
    /// </summary>
    public SymbolId AddDrawing(GroupLayer drawing, string name, Length width, Length height)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        var layers = Plain([.. drawing.Layers]);
        return Add(Symbol.Create(FreeName(name), new DrawnArt([.. layers]), width, height));
    }

    /// <summary>
    /// Whether <paramref name="layers"/> of the template can become a symbol: there are some, and none is or holds a text
    /// frame or an art frame, which show a card's own words and art.
    /// </summary>
    public bool CanMakeFrom(TemplateId template, IReadOnlyCollection<LayerId> layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        var found = Current.FindTemplate(template);
        return found is not null
            && layers.Count > 0
            && layers.All(id => found.FindLayer(id) is { } l && !Holds(l, x => x is TextLayer or ArtFrameLayer));
    }

    /// <summary>
    /// Adds a symbol drawn like <paramref name="layers"/> of the template look on the card: copies of them, in their groups,
    /// with swatches turned into their colours, in a box just around them. The template doesn't change.
    /// </summary>
    public SymbolId FromLayers(TemplateId template, IReadOnlyCollection<LayerId> layers, string name)
    {
        if (!CanMakeFrom(template, layers))
        {
            throw new ArgumentException("Only shapes, pictures and groups of them can become a symbol.", nameof(layers));
        }

        var source = Current.FindTemplate(template)!;
        var outermost = TemplateEdits.Outermost(source, layers).ToList();
        var bounds = RectD.Around(outermost.SelectMany(id => LayerGeometry.Corners(source, id)));
        var newIds = new Dictionary<LayerId, LayerId>();
        var copies = new List<Layer>();
        foreach (var id in outermost)
        {
            // Each layer inside the groups that hold it, so it is placed and looks as on the card, the outermost moved
            // so the box starts at the symbol's top-left.
            var copy = LayerPanelEdits.Renew(source.FindLayer(id)!, newIds);
            for (var parent = source.ParentOf(id); parent is not null; parent = source.ParentOf(parent.Id))
            {
                copy = parent with { Id = LayerId.New(), Layers = [copy] };
            }

            var at = copy.Transform;
            copies.Add(copy with { Transform = at with { X = at.X - Pt(bounds.X), Y = at.Y - Pt(bounds.Y) } });
        }

        var drawing = Plain(copies);
        return Add(Symbol.Create(FreeName(name), new DrawnArt([.. drawing]), Pt(Math.Max(bounds.Width, 0.01)), Pt(Math.Max(bounds.Height, 0.01))));
    }

    public void Rename(SymbolId id, string name) => Change(EditLabels.RenameSymbol, id, s => s with { Name = name.Trim() });

    /// <summary>How the symbol sits on the line: on the baseline, or centred on the lowercase letters.</summary>
    public void SetPlacement(SymbolId id, SymbolPlacement placement) => Change(EditLabels.SymbolPlacement, id, s => s with { Placement = placement });

    /// <summary>The symbol's height in text, as a fraction of the text's size (1 is as tall as the type size).</summary>
    public void SetScale(SymbolId id, double scale) => Change(EditLabels.SymbolSize, id, s => s with { Scale = scale });

    /// <summary>Whether the symbol takes the colour of the text around it.</summary>
    public void SetTint(SymbolId id, bool tint) => Change(EditLabels.SymbolTint, id, s => s with { Tint = tint });

    /// <summary>
    /// Gives a symbol new art from a file (a picture symbol is replaced, not drawn on, decision Q): its name, placement,
    /// size in text and tint stay; its natural size, and so its proportions, are the new art's. One undo step.
    /// </summary>
    public void ReplaceArt(SymbolId id, SymbolArt art, Length width, Length height)
    {
        ArgumentNullException.ThrowIfNull(art);
        var layers = art is DrawnArt drawn ? new DrawnArt([.. Plain(drawn.Layers)]) : art;
        Change(EditLabels.ReplaceSymbolArt, id, s => s with { Art = layers, Width = width, Height = height });
    }

    /// <summary>Deletes the symbol. Text that names it shows the name, flagged, until a symbol has it again.</summary>
    public void Delete(SymbolId id) => Document.Edit(EditLabels.DeleteSymbol, t => t.RemoveSymbol(id));

    /// <summary>Moves the symbol to <paramref name="index"/> in the library's list.</summary>
    public void Move(SymbolId id, int index) => Document.Edit(EditLabels.MoveSymbol, t => t.MoveSymbol(id, index));

    private static Length Pt(double points) => Length.From(points, LengthUnit.Point);

    private static bool Holds(Layer layer, Func<Layer, bool> test) =>
        test(layer) || (layer is GroupLayer g && g.Layers.Any(l => Holds(l, test)));

    // A symbol looks the same in any template, so its drawing uses colours, not the project's swatches.
    private IReadOnlyList<Layer> Plain(IReadOnlyList<Layer> layers)
    {
        var holder = Template.Create("Symbol", new PhysicalSize(Length.Millimetre(1), Length.Millimetre(1)));
        foreach (var layer in layers)
        {
            holder = holder.AddLayer(layer);
        }

        return [.. holder.MapColours(Current.Resolve).Layers];
    }

    private SymbolId Add(Symbol symbol)
    {
        Document.Edit(EditLabels.AddSymbol, t => t.AddSymbol(symbol));
        return symbol.Id;
    }

    private void Change(string label, SymbolId id, Func<Symbol, Symbol> change)
    {
        var symbol = Current.FindSymbol(id) ?? throw new KeyNotFoundException($"Symbol {id} doesn't exist.");
        var changed = change(symbol);
        if (!Equals(changed, symbol))
        {
            Document.Edit(label, t => t.UpdateSymbol(changed));
        }
    }
}
