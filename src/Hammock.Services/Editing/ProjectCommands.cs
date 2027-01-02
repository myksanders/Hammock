using System.Collections.Immutable;
using Hammock.Model;
using Hammock.Model.Conversion;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Services.Editing;

/// <summary>Why a name can't be used.</summary>
public enum NameCheck
{
    Ok,

    /// <summary>The name is empty or only spaces.</summary>
    Empty,

    /// <summary>Another field, set or choice already has this name (ignoring letter case).</summary>
    Taken,
}

/// <summary>
/// Everything the app can do to a project's structure and cards, each as one undoable edit with its label.
/// Names are trimmed. A command that would break the project's rules throws
/// <see cref="InvalidEditException"/> and changes nothing; check names first with the <c>Check…Name</c> methods
/// to show a problem as the person types.
/// </summary>
public sealed class ProjectCommands(Document document)
{
    public Document Document { get; } = document ?? throw new ArgumentNullException(nameof(document));

    private Project Current => Document.Current;

    // --- Names ---

    public NameCheck CheckFieldName(string name, FieldId? renaming = null) =>
        Check(name, Current.Schema.Fields.Where(f => f.Id != renaming).Select(f => f.Name));

    public NameCheck CheckSetName(string name, SetId? renaming = null) =>
        Check(name, Current.Sets.Where(s => s.Id != renaming).Select(s => s.Name));

    public NameCheck CheckChoiceName(FieldId field, string name, string? renaming = null) =>
        Check(name, Field(field).Choices.Where(c => c != renaming));

    /// <summary>"Name", or "Name 2", "Name 3"… if taken: a free name for a new field.</summary>
    public string FreeFieldName(string baseName) => Free(baseName, n => CheckFieldName(n) == NameCheck.Ok);

    public string FreeSetName(string baseName) => Free(baseName, n => CheckSetName(n) == NameCheck.Ok);

    // --- Project ---

    public void RenameProject(string name) => Document.Edit(EditLabels.RenameProject, t => t.SetProjectName(name.Trim()));

    // --- Fields ---

    public FieldId AddField(string name, FieldType type, IEnumerable<string>? choices = null, int? index = null)
    {
        var field = new FieldDef(FieldId.New(), name.Trim(), type, [.. (choices ?? []).Select(c => c.Trim())]);
        Document.Edit(EditLabels.AddField, t => t.AddField(field, index));
        return field.Id;
    }

    /// <summary>Renames a field. Card data stays attached: it is stored by the field's ID, not its name.</summary>
    public void RenameField(FieldId field, string name) =>
        Document.Edit(EditLabels.RenameField, t => t.UpdateField(Field(field) with { Name = name.Trim() }));

    /// <summary>Applies a planned type change (see <see cref="FieldTypeChange.Plan"/>) to the field and every card, as one step.</summary>
    public void ChangeFieldType(FieldTypeChange plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!Field(plan.Before.Id).Equals(plan.Before))
        {
            throw new InvalidOperationException("The field changed after this plan was made; plan again.");
        }

        Document.Edit(EditLabels.ChangeFieldType, t =>
        {
            plan.Apply(t);
            t.FitTemplatesToSchema();
        });
    }

    /// <summary>
    /// What a planned type change takes out of templates and sets: bindings the new type can't give, rules comparing
    /// with values it can't hold. <see cref="ChangeFieldType"/> removes them in the same step.
    /// </summary>
    public IReadOnlyList<FieldUse> UsesBrokenBy(FieldTypeChange plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return FieldUses.Broken(Current, WithField(plan.After));
    }

    /// <summary>The text, bindings and rules that use a field: what <see cref="DeleteField"/> takes out with it.</summary>
    public IReadOnlyList<FieldUse> UsesOf(FieldId field) =>
        FieldUses.Broken(Current, new Schema(Current.Schema.Fields.Remove(Field(field))));

    /// <summary>The rules that compare with a choice: what <see cref="RemoveChoice"/> takes out or narrows.</summary>
    public IReadOnlyList<FieldUse> UsesOf(FieldId field, string choice)
    {
        var def = Field(field);
        return FieldUses.Broken(Current, WithField(def with { Choices = def.Choices.Remove(choice) }));
    }

    /// <summary>How many cards have a value in a field: what deleting it would remove (until undone).</summary>
    public int CountValues(FieldId field) => Current.Cards.Values.Count(c => c.Values.ContainsKey(field));

    /// <summary>Deletes a field, its values on every card, and what templates and sets use it (see <see cref="UsesOf(FieldId)"/>).</summary>
    public void DeleteField(FieldId field) => Document.Edit(EditLabels.DeleteField, t =>
    {
        t.RemoveField(field);
        t.FitTemplatesToSchema();
    });

    public void MoveField(FieldId field, int index) => Document.Edit(EditLabels.MoveField, t => t.MoveField(field, index));

    private Schema WithField(FieldDef field) => new(Current.Schema.Fields.SetItem(Current.Schema.IndexOf(field.Id), field));

    // --- Choices ---

    public void AddChoice(FieldId field, string choice) =>
        Document.Edit(EditLabels.AddChoice, t => t.UpdateField(Field(field) with { Choices = Field(field).Choices.Add(choice.Trim()) }));

    /// <summary>Renames a choice on the field, on every card that uses it, and in every rule that compares with it.</summary>
    public void RenameChoice(FieldId field, string from, string to)
    {
        to = to.Trim();
        Document.Edit(EditLabels.RenameChoice, t =>
        {
            var def = Field(field);
            var index = IndexOfChoice(def, from);
            t.UpdateField(def with { Choices = def.Choices.SetItem(index, to) });
            ReplaceOnCards(t, field, c => c == from ? to : c);
            t.RenameChoicesInRules(field, c => c == from ? to : c);
        });
    }

    /// <summary>Cards that use a choice: what removing it would clear (until undone).</summary>
    public int CountCardsUsing(FieldId field, string choice) =>
        Current.Cards.Values.Count(c => c.Get(field) switch
        {
            ChoiceValue v => v.Choice == choice,
            MultiChoiceValue m => m.Choices.Contains(choice),
            _ => false,
        });

    /// <summary>Removes a choice from the field, from every card that uses it, and from rules (see <see cref="UsesOf(FieldId, string)"/>).</summary>
    public void RemoveChoice(FieldId field, string choice) => Document.Edit(EditLabels.RemoveChoice, t =>
    {
        var def = Field(field);
        t.UpdateField(def with { Choices = def.Choices.RemoveAt(IndexOfChoice(def, choice)) });
        ReplaceOnCards(t, field, c => c == choice ? null : c);
        t.FitTemplatesToSchema();
    });

    /// <summary>Merges choices into one: cards using any of <paramref name="from"/> get <paramref name="into"/>.</summary>
    public void MergeChoices(FieldId field, IReadOnlyCollection<string> from, string into)
    {
        ArgumentNullException.ThrowIfNull(from);
        Document.Edit(EditLabels.MergeChoices, t =>
        {
            var def = Field(field);
            _ = IndexOfChoice(def, into);
            foreach (var choice in from)
            {
                _ = IndexOfChoice(def, choice);
            }

            t.UpdateField(def with { Choices = def.Choices.RemoveAll(c => c != into && from.Contains(c)) });
            ReplaceOnCards(t, field, c => from.Contains(c) ? into : c);
            t.RenameChoicesInRules(field, c => from.Contains(c) ? into : c);
        });
    }

    public void MoveChoice(FieldId field, string choice, int index) => Document.Edit(EditLabels.MoveChoice, t =>
    {
        var def = Field(field);
        t.UpdateField(def with { Choices = def.Choices.RemoveAt(IndexOfChoice(def, choice)).Insert(index, choice) });
    });

    // --- Sets ---

    public SetId AddSet(string name, PhysicalSize? cardSize = null)
    {
        var set = CardSet.Create(name.Trim(), cardSize);
        Document.Edit(EditLabels.AddSet, t => t.AddSet(set));
        return set.Id;
    }

    public void RenameSet(SetId set, string name) =>
        Document.Edit(EditLabels.RenameSet, t => t.UpdateSet(Set(set) with { Name = name.Trim() }));

    /// <summary>
    /// Changes the size of cards: the set's or a template's, the templates' design and the art placed on cards by hand, as one
    /// undo step (ADR 0065). Returns the templates that were copied, as others still use them at their old size, with their copies.
    /// </summary>
    public IReadOnlyDictionary<TemplateId, TemplateId> ChangeCardSize(CardResize resize)
    {
        ArgumentNullException.ThrowIfNull(resize);
        IReadOnlyDictionary<TemplateId, TemplateId>? copies = null;
        Document.Edit(EditLabels.ChangeCardSize, t => copies = resize.Apply(t));
        return copies!;
    }

    /// <summary>Changes the size of a whole set's cards, their design scaled to fit.</summary>
    public void ChangeCardSize(SetId set, PhysicalSize size) => ChangeCardSize(CardResize.Of(Document.Current, set, null, size, ResizeDesign.Scale));

    public void MoveSet(SetId set, int index) => Document.Edit(EditLabels.MoveSet, t => t.MoveSet(set, index));

    /// <summary>
    /// Deletes a set. Its cards move to <paramref name="moveCardsTo"/>, or, when that is null, are deleted with
    /// it. Either way it is one step, and undo brings everything back.
    /// </summary>
    public void DeleteSet(SetId set, SetId? moveCardsTo) => Document.Edit(EditLabels.DeleteSet, t =>
    {
        foreach (var card in t.Project.CardsIn(set).ToList())
        {
            if (moveCardsTo is { } target)
            {
                t.UpdateCard(card with { Set = target });
            }
            else
            {
                t.RemoveCard(card.Id);
            }
        }

        t.RemoveSet(set);
    });

    public void MoveCards(IEnumerable<CardId> cards, SetId set)
    {
        ArgumentNullException.ThrowIfNull(cards);
        Document.Edit(EditLabels.MoveCards, t =>
        {
            foreach (var id in cards)
            {
                t.UpdateCard(id, c => c with { Set = set });
            }
        });
    }

    // --- Cards ---

    public CardId AddCard(SetId set, IEnumerable<KeyValuePair<FieldId, FieldValue>>? values = null)
    {
        var card = Card.Create(set);
        foreach (var (field, value) in values ?? [])
        {
            card = card.With(field, value);
        }

        Document.Edit(EditLabels.AddCard, t => t.AddCard(card));
        return card.Id;
    }

    /// <summary>Copies cards, values and set included. Returns the new cards' IDs, in the order given.</summary>
    public ImmutableArray<CardId> DuplicateCards(IEnumerable<CardId> cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        var copies = ImmutableArray.CreateBuilder<CardId>();
        Document.Edit(EditLabels.DuplicateCards, t =>
        {
            foreach (var id in cards)
            {
                var copy = t.GetCard(id) with { Id = CardId.New() };
                t.AddCard(copy);
                copies.Add(copy.Id);
            }
        });
        return copies.ToImmutable();
    }

    public void DeleteCards(IEnumerable<CardId> cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        Document.Edit(EditLabels.DeleteCards, t =>
        {
            foreach (var id in cards)
            {
                t.RemoveCard(id);
            }
        });
    }

    /// <summary>Sets one value; null or empty clears it.</summary>
    public void SetValue(CardId card, FieldId field, FieldValue? value) =>
        Document.Edit(EditLabels.EditValue, t => t.SetValue(card, field, value));

    /// <summary>Bulk edit: sets the same value on many cards, as one step.</summary>
    public void SetValues(IEnumerable<CardId> cards, FieldId field, FieldValue? value)
    {
        ArgumentNullException.ThrowIfNull(cards);
        Document.Edit(EditLabels.EditValues, t =>
        {
            foreach (var id in cards)
            {
                t.SetValue(id, field, value);
            }
        });
    }

    /// <summary>
    /// Find and Replace: puts each change's new text in its card's field, as one step. Text replaced by nothing empties
    /// the field, as clearing a cell does. Changes to cards deleted since they were found are skipped.
    /// </summary>
    public void ReplaceText(IEnumerable<TextChange> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var list = changes.Where(c => Current.Cards.ContainsKey(c.Card)).ToList();
        if (list.Count == 0)
        {
            return;
        }

        Document.Edit(EditLabels.ReplaceText, t =>
        {
            foreach (var change in list)
            {
                t.SetValue(change.Card, change.Field, change.After.Length == 0 ? null : new TextValue(change.After));
            }
        });
    }

    /// <summary>Makes the project what it was in a snapshot, as one undoable step.</summary>
    public void RestoreSnapshot(Project snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        Document.Edit(EditLabels.RestoreSnapshot, t => t.ReplaceProject(snapshot));
    }

    private FieldDef Field(FieldId id) => Current.Schema.Find(id) ?? throw new KeyNotFoundException($"Field {id} doesn't exist.");

    private CardSet Set(SetId id) => Current.FindSet(id) ?? throw new KeyNotFoundException($"Set {id} doesn't exist.");

    private static int IndexOfChoice(FieldDef field, string choice)
    {
        var index = field.Choices.IndexOf(choice, StringComparer.Ordinal);
        return index >= 0 ? index : throw new KeyNotFoundException($"Field \"{field.Name}\" has no choice \"{choice}\".");
    }

    // Rewrites the field's value on every card through a choice mapping; null removes the choice.
    private static void ReplaceOnCards(Transaction t, FieldId field, Func<string, string?> map)
    {
        foreach (var card in t.Project.Cards.Values.ToList())
        {
            FieldValue? updated = card.Get(field) switch
            {
                ChoiceValue c => map(c.Choice) is { } m ? new ChoiceValue(m) : null,
                MultiChoiceValue m => new MultiChoiceValue([.. m.Choices.Select(map).OfType<string>().Distinct(StringComparer.Ordinal)]),
                var other => other,
            };
            t.UpdateCard(card.With(field, updated));
        }
    }

    private static NameCheck Check(string name, IEnumerable<string> others)
    {
        ArgumentNullException.ThrowIfNull(name);
        var trimmed = name.Trim();
        return trimmed.Length == 0 ? NameCheck.Empty
            : others.Any(o => string.Equals(o.Trim(), trimmed, StringComparison.OrdinalIgnoreCase)) ? NameCheck.Taken
            : NameCheck.Ok;
    }

    private static string Free(string baseName, Func<string, bool> isFree)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseName);
        var name = baseName.Trim();
        for (var n = 2; !isFree(name); n++)
        {
            name = $"{baseName.Trim()} {n}";
        }

        return name;
    }
}
