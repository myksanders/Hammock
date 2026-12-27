using System.Collections.Immutable;
using Hammock.Model.Printing;
using Hammock.Model.Templates;

namespace Hammock.Model.Editing;

/// <summary>
/// The operations one edit can make. It works on its own copy: nothing is visible outside until the edit
/// finishes, passes validation and is accepted, and if the edit throws, its changes are simply dropped.
/// Every operation records what it touched.
/// </summary>
public sealed class Transaction
{
    internal Transaction(Project start) => Project = start;

    /// <summary>The project as this edit has left it so far.</summary>
    public Project Project { get; private set; }

    public Touched Touched { get; } = new();

    // --- Project ---

    public void SetProjectName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Project = Project with { Name = name };
        Touched.Structure = true;
    }

    // --- Fields ---

    /// <summary>Adds a field at the end of the schema, or at <paramref name="index"/>.</summary>
    public void AddField(FieldDef field, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (Project.Schema.Find(field.Id) is not null)
        {
            throw new ArgumentException($"Field {field.Id} already exists.", nameof(field));
        }

        var fields = Project.Schema.Fields;
        SetFields(index is { } i ? fields.Insert(i, field) : fields.Add(field));
        Touched.Fields.Add(field.Id);
    }

    /// <summary>Replaces the field with the same ID: a rename, a new type, new choices.</summary>
    public void UpdateField(FieldDef field)
    {
        ArgumentNullException.ThrowIfNull(field);
        var index = IndexOfField(field.Id);
        SetFields(Project.Schema.Fields.SetItem(index, field));
        Touched.Fields.Add(field.Id);
    }

    /// <summary>Removes a field, and its value from every card.</summary>
    public void RemoveField(FieldId id)
    {
        var index = IndexOfField(id);
        SetFields(Project.Schema.Fields.RemoveAt(index));
        Touched.Fields.Add(id);
        foreach (var card in Project.Cards.Values.Where(c => c.Values.ContainsKey(id)).ToList())
        {
            PutCard(card.With(id, null));
        }
    }

    public void MoveField(FieldId id, int newIndex)
    {
        var fields = Project.Schema.Fields;
        var field = fields[IndexOfField(id)];
        SetFields(fields.Remove(field).Insert(newIndex, field));
        Touched.Fields.Add(id);
    }

    // --- Sets ---

    public void AddSet(CardSet set, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        if (Project.FindSet(set.Id) is not null)
        {
            throw new ArgumentException($"Set {set.Id} already exists.", nameof(set));
        }

        Project = Project with { Sets = index is { } i ? Project.Sets.Insert(i, set) : Project.Sets.Add(set) };
        Touched.Sets.Add(set.Id);
    }

    public void UpdateSet(CardSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        Project = Project with { Sets = Project.Sets.SetItem(IndexOfSet(set.Id), set) };
        Touched.Sets.Add(set.Id);
    }

    /// <summary>Removes an empty set. A set that still has cards can't be removed: move or delete them first.</summary>
    public void RemoveSet(SetId id)
    {
        var index = IndexOfSet(id);
        if (Project.Cards.Values.Any(c => c.Set == id))
        {
            throw new InvalidOperationException($"Set {id} still has cards.");
        }

        Project = Project with { Sets = Project.Sets.RemoveAt(index) };
        Touched.Sets.Add(id);
        FitPrintSetups(s => s.Sets.Contains(id) ? s with { Sets = [.. s.Sets.Where(x => x != id)] } : s);
    }

    // --- Print setups (Phase 4, decision U) ---

    public void AddPrintSetup(PrintSetup setup, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(setup);
        if (Project.FindPrintSetup(setup.Id) is not null)
        {
            throw new ArgumentException($"Print setup {setup.Id} already exists.", nameof(setup));
        }

        Project = Project with { PrintSetups = Project.PrintSetups.Insert(index ?? Project.PrintSetups.Count, setup) };
        Touched.Structure = true;
    }

    /// <summary>Replaces the project's setup with the same ID. Hammock's starting setups can't be changed: copy one.</summary>
    public void UpdatePrintSetup(PrintSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        Project = Project with { PrintSetups = Project.PrintSetups.SetItem(IndexOfPrintSetup(setup.Id), setup) };
        Touched.Structure = true;
    }

    public void RemovePrintSetup(PrintSetupId id)
    {
        Project = Project with { PrintSetups = Project.PrintSetups.RemoveAt(IndexOfPrintSetup(id)) };
        Touched.Structure = true;
    }

    public void MovePrintSetup(PrintSetupId id, int newIndex)
    {
        var setup = Project.PrintSetups[IndexOfPrintSetup(id)];
        Project = Project with { PrintSetups = Project.PrintSetups.Remove(setup).Insert(newIndex, setup) };
        Touched.Structure = true;
    }

    private int IndexOfPrintSetup(PrintSetupId id)
    {
        var index = Project.PrintSetups.FindIndex(s => s.Id == id);
        return index >= 0 ? index : throw new KeyNotFoundException($"Print setup {id} isn't one of the project's own.");
    }

    // Replaces each setup with what fit makes of it, when that is a different one.
    private void FitPrintSetups(Func<PrintSetup, PrintSetup> fit)
    {
        var fitted = Project.PrintSetups.Select(fit).ToImmutableList();
        if (!fitted.SequenceEqual(Project.PrintSetups))
        {
            Project = Project with { PrintSetups = fitted };
            Touched.Structure = true;
        }
    }

    public void MoveSet(SetId id, int newIndex)
    {
        var set = Project.Sets[IndexOfSet(id)];
        Project = Project with { Sets = Project.Sets.Remove(set).Insert(newIndex, set) };
        Touched.Sets.Add(id);
    }

    // --- Swatches ---

    public void AddSwatch(Swatch swatch, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(swatch);
        if (Project.FindSwatch(swatch.Id) is not null)
        {
            throw new ArgumentException($"Swatch {swatch.Id} already exists.", nameof(swatch));
        }

        Project = Project with { Swatches = Project.Swatches.Insert(index ?? Project.Swatches.Count, swatch) };
        Touched.Structure = true;
    }

    /// <summary>Replaces the swatch with the same ID: a new name or colour. Every layer using it changes with it.</summary>
    public void UpdateSwatch(Swatch swatch)
    {
        ArgumentNullException.ThrowIfNull(swatch);
        Project = Project with { Swatches = Project.Swatches.SetItem(IndexOfSwatch(swatch.Id), swatch) };
        Touched.Structure = true;
    }

    /// <summary>
    /// Removes a swatch. Layers that used it keep its colour as a plain colour of their own, so no card changes
    /// look (as deleting a global swatch in Illustrator).
    /// </summary>
    public void RemoveSwatch(SwatchId id)
    {
        var swatch = Project.Swatches[IndexOfSwatch(id)];
        foreach (var template in Project.Templates.Values.ToList())
        {
            var updated = template.MapColours(c => c is SwatchColour s && s.Swatch == id ? swatch.Colour : c);
            if (!ReferenceEquals(updated, template))
            {
                PutTemplate(updated);
            }
        }

        Project = Project with
        {
            Swatches = Project.Swatches.Remove(swatch),
            ParagraphStyles = [.. Project.ParagraphStyles.Select(p => p with
            {
                Style = TemplateColours.Map(p.Style, c => c is SwatchColour s && s.Swatch == id ? swatch.Colour : c),
            })],
            Keywords = [.. Project.Keywords.Select(k => k with { Style = k.Style.MapColours(c => c is SwatchColour s && s.Swatch == id ? swatch.Colour : c) })],
            ReminderStyle = Project.ReminderStyle.MapColours(c => c is SwatchColour s && s.Swatch == id ? swatch.Colour : c),
            TextRules = [.. Project.TextRules.Select(r => r with { Style = r.Style.MapColours(c => c is SwatchColour s && s.Swatch == id ? swatch.Colour : c) })],
        };
        Touched.Structure = true;
    }

    public void MoveSwatch(SwatchId id, int newIndex)
    {
        var swatch = Project.Swatches[IndexOfSwatch(id)];
        Project = Project with { Swatches = Project.Swatches.Remove(swatch).Insert(newIndex, swatch) };
        Touched.Structure = true;
    }

    private int IndexOfSwatch(SwatchId id)
    {
        var index = Project.Swatches.FindIndex(s => s.Id == id);
        return index >= 0 ? index : throw new KeyNotFoundException($"Swatch {id} doesn't exist.");
    }

    // --- Symbols ---

    public void AddSymbol(Symbol symbol, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        if (Project.FindSymbol(symbol.Id) is not null)
        {
            throw new ArgumentException($"Symbol {symbol.Id} already exists.", nameof(symbol));
        }

        Project = Project with { Symbols = Project.Symbols.Insert(index ?? Project.Symbols.Count, symbol) };
        Touched.Structure = true;
    }

    /// <summary>Replaces the symbol with the same ID: a new name, look or way of sitting in text.</summary>
    public void UpdateSymbol(Symbol symbol)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        Project = Project with { Symbols = Project.Symbols.SetItem(IndexOfSymbol(symbol.Id), symbol) };
        Touched.Structure = true;
    }

    /// <summary>Removes a symbol. Card text naming it then shows <c>{Name}</c>, flagged, until a symbol has that name again.</summary>
    public void RemoveSymbol(SymbolId id)
    {
        Project = Project with { Symbols = Project.Symbols.RemoveAt(IndexOfSymbol(id)) };
        Touched.Structure = true;
    }

    public void MoveSymbol(SymbolId id, int newIndex)
    {
        var symbol = Project.Symbols[IndexOfSymbol(id)];
        Project = Project with { Symbols = Project.Symbols.Remove(symbol).Insert(newIndex, symbol) };
        Touched.Structure = true;
    }

    private int IndexOfSymbol(SymbolId id)
    {
        var index = Project.Symbols.FindIndex(s => s.Id == id);
        return index >= 0 ? index : throw new KeyNotFoundException($"Symbol {id} doesn't exist.");
    }

    // --- Keywords (ADR 0031) ---

    public void AddKeyword(Keyword keyword, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(keyword);
        if (Project.FindKeyword(keyword.Id) is not null)
        {
            throw new ArgumentException($"Keyword {keyword.Id} already exists.", nameof(keyword));
        }

        Project = Project with { Keywords = Project.Keywords.Insert(index ?? Project.Keywords.Count, keyword) };
        Touched.Structure = true;
    }

    /// <summary>Replaces the keyword with the same ID: new spellings, look or reminder.</summary>
    public void UpdateKeyword(Keyword keyword)
    {
        ArgumentNullException.ThrowIfNull(keyword);
        Project = Project with { Keywords = Project.Keywords.SetItem(IndexOfKeyword(keyword.Id), keyword) };
        Touched.Structure = true;
    }

    /// <summary>Removes a keyword: card text that used it shows its words plainly again.</summary>
    public void RemoveKeyword(KeywordId id)
    {
        Project = Project with { Keywords = Project.Keywords.RemoveAt(IndexOfKeyword(id)) };
        Touched.Structure = true;
    }

    public void MoveKeyword(KeywordId id, int newIndex)
    {
        var keyword = Project.Keywords[IndexOfKeyword(id)];
        Project = Project with { Keywords = Project.Keywords.Remove(keyword).Insert(newIndex, keyword) };
        Touched.Structure = true;
    }

    /// <summary>Sets the light every light node uses unless told otherwise.</summary>
    public void SetLight(GlobalLight light)
    {
        ArgumentNullException.ThrowIfNull(light);
        Project = Project with { Light = light };
        Touched.Structure = true;
    }

    /// <summary>Sets the foil and height every card is finished with.</summary>
    public void SetFinishes(ProjectFinishes finishes)
    {
        ArgumentNullException.ThrowIfNull(finishes);
        Project = Project with { Finishes = finishes };
        Touched.Structure = true;
    }

    /// <summary>How every keyword's reminder text looks.</summary>
    public void SetReminderStyle(CharacterStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        Project = Project with { ReminderStyle = style };
        Touched.Structure = true;
    }

    private int IndexOfKeyword(KeywordId id)
    {
        var index = Project.Keywords.FindIndex(k => k.Id == id);
        return index >= 0 ? index : throw new KeyNotFoundException($"Keyword {id} doesn't exist.");
    }

    // --- Text rules (ADR 0032) ---

    public void AddTextRule(TextRule rule, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (Project.FindTextRule(rule.Id) is not null)
        {
            throw new ArgumentException($"Text rule {rule.Id} already exists.", nameof(rule));
        }

        Project = Project with { TextRules = Project.TextRules.Insert(index ?? Project.TextRules.Count, rule) };
        Touched.Structure = true;
    }

    /// <summary>Replaces the text rule with the same ID.</summary>
    public void UpdateTextRule(TextRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        Project = Project with { TextRules = Project.TextRules.SetItem(IndexOfTextRule(rule.Id), rule) };
        Touched.Structure = true;
    }

    public void RemoveTextRule(TextRuleId id)
    {
        Project = Project with { TextRules = Project.TextRules.RemoveAt(IndexOfTextRule(id)) };
        Touched.Structure = true;
    }

    /// <summary>Moves a text rule; a later rule's style goes on top of an earlier one's.</summary>
    public void MoveTextRule(TextRuleId id, int newIndex)
    {
        var rule = Project.TextRules[IndexOfTextRule(id)];
        Project = Project with { TextRules = Project.TextRules.Remove(rule).Insert(newIndex, rule) };
        Touched.Structure = true;
    }

    private int IndexOfTextRule(TextRuleId id)
    {
        var index = Project.TextRules.FindIndex(r => r.Id == id);
        return index >= 0 ? index : throw new KeyNotFoundException($"Text rule {id} doesn't exist.");
    }

    // --- Paragraph styles ---

    public void AddParagraphStyle(ParagraphStyle style, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (Project.FindParagraphStyle(style.Id) is not null)
        {
            throw new ArgumentException($"Paragraph style {style.Id} already exists.", nameof(style));
        }

        Project = Project with { ParagraphStyles = Project.ParagraphStyles.Insert(index ?? Project.ParagraphStyles.Count, style) };
        Touched.Structure = true;
    }

    /// <summary>
    /// Replaces the paragraph style with the same ID: a new name or look. Every paragraph linked to it takes the new look,
    /// in the same edit, so a paragraph's own look is always what it shows.
    /// </summary>
    public void UpdateParagraphStyle(ParagraphStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        Project = Project with { ParagraphStyles = Project.ParagraphStyles.SetItem(IndexOfParagraphStyle(style.Id), style) };
        foreach (var template in Project.Templates.Values.ToList())
        {
            var updated = template.MapParagraphs(p => p.Linked == style.Id && !Equals(p.Style, style.Style) ? p with { Style = style.Style } : p);
            if (!ReferenceEquals(updated, template))
            {
                PutTemplate(updated);
            }
        }

        Touched.Structure = true;
    }

    /// <summary>Removes a paragraph style. Paragraphs linked to it keep its look as their own, so no card changes look.</summary>
    public void RemoveParagraphStyle(ParagraphStyleId id)
    {
        var style = Project.ParagraphStyles[IndexOfParagraphStyle(id)];
        foreach (var template in Project.Templates.Values.ToList())
        {
            var updated = template.MapParagraphs(p => p.Linked == id ? p with { Style = style.Style, Linked = null } : p);
            if (!ReferenceEquals(updated, template))
            {
                PutTemplate(updated);
            }
        }

        Project = Project with { ParagraphStyles = Project.ParagraphStyles.Remove(style) };
        Touched.Structure = true;
    }

    public void MoveParagraphStyle(ParagraphStyleId id, int newIndex)
    {
        var style = Project.ParagraphStyles[IndexOfParagraphStyle(id)];
        Project = Project with { ParagraphStyles = Project.ParagraphStyles.Remove(style).Insert(newIndex, style) };
        Touched.Structure = true;
    }

    private int IndexOfParagraphStyle(ParagraphStyleId id)
    {
        var index = Project.ParagraphStyles.FindIndex(s => s.Id == id);
        return index >= 0 ? index : throw new KeyNotFoundException($"Paragraph style {id} doesn't exist.");
    }

    // --- Card art ---

    /// <summary>Sets where the cards' art is found: the art folder and the file name pattern.</summary>
    public void SetArtSource(ArtSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Project = Project with { Art = source };
        Touched.Structure = true;
    }

    // --- Templates ---

    public void AddTemplate(Template template)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (Project.Templates.ContainsKey(template.Id))
        {
            throw new ArgumentException($"Template {template.Id} already exists.", nameof(template));
        }

        PutTemplate(template);
    }

    /// <summary>Replaces the template with the same ID.</summary>
    public void UpdateTemplate(Template template)
    {
        ArgumentNullException.ThrowIfNull(template);
        _ = GetTemplate(template.Id);
        PutTemplate(template);
    }

    /// <summary>Replaces a template with what <paramref name="change"/> makes of it, e.g. one layer moved.</summary>
    public void UpdateTemplate(TemplateId id, Func<Template, Template> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var template = change(GetTemplate(id));
        if (template.Id != id)
        {
            throw new InvalidOperationException("A template's ID can't change.");
        }

        PutTemplate(template);
    }

    /// <summary>Removes a template. Sets that still use it must be changed in the same edit, or the edit is refused.</summary>
    public void RemoveTemplate(TemplateId id)
    {
        _ = GetTemplate(id);
        Project = Project with { Templates = Project.Templates.Remove(id) };
        Touched.Templates.Add(id);

        // Fronts that used it as their back have none now.
        foreach (var front in Project.Templates.Values.Where(t => t.Back == id).ToList())
        {
            PutTemplate(front with { Back = null });
        }

        if (Project.TextRules.Any(r => r.Templates?.Contains(id) == true))
        {
            Project = Project with
            {
                TextRules = [.. Project.TextRules.Select(r => r.Templates?.Contains(id) == true ? r with { Templates = [.. r.Templates.Value.Where(t => t != id)] } : r)],
            };
            Touched.Structure = true;
        }
    }

    /// <summary>
    /// Renames choices of a field wherever variant rules, show conditions and template rules compare with them, e.g. after a choice
    /// is renamed or merged on the field itself. <paramref name="rename"/> returns the new name, or the same one.
    /// </summary>
    public void RenameChoicesInRules(FieldId field, Func<string, string> rename)
    {
        ArgumentNullException.ThrowIfNull(rename);
        Condition Map(Condition condition) => RuleChoices.Rename(condition, field, rename);

        foreach (var template in Project.Templates.Values.ToList())
        {
            var rules = template.Rules.Select(r => r with { When = Map(r.When) }).ToList();
            var conditions = template.ShowConditions.Select(c => c with { When = Map(c.When) }).ToList();
            if (!rules.SequenceEqual(template.Rules) || !conditions.SequenceEqual(template.ShowConditions))
            {
                PutTemplate(template with { Rules = [.. rules], ShowConditions = [.. conditions] });
            }
        }

        foreach (var set in Project.Sets.ToList())
        {
            var rules = set.TemplateRules.Select(r => r with { When = Map(r.When) }).ToList();
            if (!rules.SequenceEqual(set.TemplateRules))
            {
                UpdateSet(set with { TemplateRules = [.. rules] });
            }
        }

        FitPrintSetups(s => s.Only is { } only && Map(only) is var renamed && !renamed.Equals(only) ? s with { Only = renamed } : s);
    }

    /// <summary>
    /// Takes out of templates and sets what no longer fits the schema as this edit has left it (text showing a deleted
    /// field, bindings and rules using a deleted field or choice, or one whose type changed), as
    /// <see cref="FieldUses.Repair(Template, Schema)"/> describes. Call it after changing the schema, in the same edit.
    /// </summary>
    public void FitTemplatesToSchema()
    {
        var schema = Project.Schema;
        foreach (var template in Project.Templates.Values.ToList())
        {
            if (FieldUses.Repair(template, schema) is var repaired && !ReferenceEquals(repaired, template))
            {
                PutTemplate(repaired);
            }
        }

        foreach (var set in Project.Sets.ToList())
        {
            if (FieldUses.Repair(set, schema) is var repaired && !ReferenceEquals(repaired, set))
            {
                UpdateSet(repaired);
            }
        }

        FitPrintSetups(s => FieldUses.Repair(s, schema));
    }

    public Template GetTemplate(TemplateId id) =>
        Project.Templates.TryGetValue(id, out var template) ? template : throw new KeyNotFoundException($"Template {id} doesn't exist.");

    private void PutTemplate(Template template)
    {
        Project = Project with { Templates = Project.Templates.SetItem(template.Id, template) };
        Touched.Templates.Add(template.Id);
    }

    // --- Cards ---

    public void AddCard(Card card)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (Project.Cards.ContainsKey(card.Id))
        {
            throw new ArgumentException($"Card {card.Id} already exists.", nameof(card));
        }

        PutCard(card);
    }

    /// <summary>Replaces the card with the same ID.</summary>
    public void UpdateCard(Card card)
    {
        ArgumentNullException.ThrowIfNull(card);
        _ = GetCard(card.Id);
        PutCard(card);
    }

    /// <summary>Replaces a card with what <paramref name="change"/> makes of it.</summary>
    public void UpdateCard(CardId id, Func<Card, Card> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var card = change(GetCard(id));
        if (card.Id != id)
        {
            throw new InvalidOperationException("A card's ID can't change.");
        }

        PutCard(card);
    }

    /// <summary>Sets one field of one card; null or empty clears it.</summary>
    public void SetValue(CardId card, FieldId field, FieldValue? value) => UpdateCard(card, c => c.With(field, value));

    public void RemoveCard(CardId id)
    {
        _ = GetCard(id);
        Project = Project with { Cards = Project.Cards.Remove(id) };
        Touched.Cards.Add(id);
    }

    /// <summary>
    /// Replaces everything (name, sets, fields, cards) with <paramref name="replacement"/>, e.g. when a snapshot
    /// is restored. Every item present before or after counts as touched.
    /// </summary>
    public void ReplaceProject(Project replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        Touched.UnionWith(Touched.Everything(Project, replacement));
        Project = replacement;
    }

    public Card GetCard(CardId id) =>
        Project.Cards.TryGetValue(id, out var card) ? card : throw new KeyNotFoundException($"Card {id} doesn't exist.");

    private void PutCard(Card card)
    {
        Project = Project with { Cards = Project.Cards.SetItem(card.Id, card) };
        Touched.Cards.Add(card.Id);
    }

    private void SetFields(ImmutableList<FieldDef> fields) => Project = Project with { Schema = new Schema(fields) };

    private int IndexOfField(FieldId id)
    {
        var index = Project.Schema.IndexOf(id);
        return index >= 0 ? index : throw new KeyNotFoundException($"Field {id} doesn't exist.");
    }

    private int IndexOfSet(SetId id)
    {
        var index = Project.Sets.FindIndex(s => s.Id == id);
        return index >= 0 ? index : throw new KeyNotFoundException($"Set {id} doesn't exist.");
    }
}
