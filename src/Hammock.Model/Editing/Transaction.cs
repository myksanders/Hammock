using System.Collections.Immutable;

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
    }

    public void MoveSet(SetId id, int newIndex)
    {
        var set = Project.Sets[IndexOfSet(id)];
        Project = Project with { Sets = Project.Sets.Remove(set).Insert(newIndex, set) };
        Touched.Sets.Add(id);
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
