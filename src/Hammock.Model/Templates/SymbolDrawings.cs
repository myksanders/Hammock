using Hammock.Model.Units;

namespace Hammock.Model.Templates;

/// <summary>
/// A drawn symbol seen as a template, so the design canvas can edit it in place with every tool (decision Q, canvas
/// batch step 10, ADR 0038). The view has the symbol's ID as its template ID, the symbol's box as its card (no bleed or
/// safe area), and the symbol's layers; it never holds rules, links to fields, show conditions or guides, since a
/// symbol looks the same on every card.
/// </summary>
public static class SymbolDrawings
{
    /// <summary>The template ID the view of a symbol goes by: the symbol's own ID, which no template has.</summary>
    public static TemplateId ViewOf(SymbolId symbol) => new(symbol.Value);

    /// <summary>The symbol a view's ID stands for.</summary>
    public static SymbolId SymbolOf(TemplateId view) => new(view.Value);

    /// <summary>The drawn symbol <paramref name="id"/> stands for, seen as a template; null when there is none.</summary>
    public static Template? View(Project project, TemplateId id)
    {
        ArgumentNullException.ThrowIfNull(project);
        return project.FindSymbol(SymbolOf(id)) is { Art: DrawnArt drawn } symbol
            ? new Template(id, symbol.Name, new PhysicalSize(symbol.Width, symbol.Height), Length.Zero, Length.Zero, drawn.Layers, [])
            : null;
    }

    /// <summary>
    /// The symbol with the view's layers as its drawing, their colours made plain (a symbol looks the same in any project
    /// colour scheme). Throws <see cref="Editing.InvalidEditException"/> when the view gained what a symbol can't hold.
    /// </summary>
    public static Symbol Write(Project project, Template view)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(view);
        var symbol = project.FindSymbol(SymbolOf(view.Id)) ?? throw new KeyNotFoundException($"Symbol {SymbolOf(view.Id)} doesn't exist.");
        if (!view.Rules.IsEmpty || !view.Bindings.IsEmpty || !view.ShowConditions.IsEmpty || !view.Looks.IsEmpty || !view.Guides.IsEmpty || !view.Reminders)
        {
            throw new Editing.InvalidEditException(["A symbol looks the same on every card: it can't follow card data, and it has no guides."]);
        }

        return symbol with { Art = new DrawnArt(view.MapColours(project.Resolve).Layers) };
    }
}
