using System.Collections.Immutable;
using Hammock.Model.Projects;

namespace Hammock.Model.Editing;

/// <summary>
/// Builds the next version of a project inside <see cref="Document.Edit"/> or a gesture update.
/// Every change goes through one of these methods, which record what they touched; that is how the
/// document reports exactly what changed without comparing the whole project. Rules that span several
/// changes (a card's set must exist, a value must suit its field) are checked when the transaction
/// ends, so a multi-step change such as converting a field's type may pass through in-between states.
/// If the change throws, or a rule is broken, nothing is applied.
/// </summary>
public sealed class Transaction
{
    private readonly Project _start;
    private bool _finished;

    internal Transaction(Project start)
    {
        _start = start;
        Project = start;
    }

    /// <summary>The version being built: the start plus every change made so far in this transaction.</summary>
    public Project Project { get; private set; }

    internal Touches Touched { get; } = new();

    // ---- The project itself ----

    public void RenameProject(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Change(p => string.Equals(p.Name, name, StringComparison.Ordinal) ? p : p with { Name = name });
        Touched.ProjectSettings = true;
    }

    // ---- Fields ----

    /// <summary>Adds a field at <paramref name="index"/>, or at the end.</summary>
    public void AddField(FieldDef field, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (Project.FindField(field.Id) is not null)
        {
            throw new InvalidOperationException($"The project already has a field with ID {field.Id}.");
        }

        Change(p => p with { Fields = p.Fields.Insert(InsertionIndex(index, p.Fields.Count), field) });
        Touched.Fields.Add(field.Id);
        Touched.FieldOrder = true;
    }

    /// <summary>Replaces a field with a changed copy (new name, type or choices). Its ID cannot change.</summary>
    public void UpdateField(FieldId id, Func<FieldDef, FieldDef> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var index = IndexOfField(id);
        var old = Project.Fields[index];
        var updated = change(old) ?? throw new InvalidOperationException("A field update returned nothing.");
        if (ReferenceEquals(updated, old))
        {
            return;
        }

        if (updated.Id != id)
        {
            throw new InvalidOperationException("A field's ID never changes.");
        }

        Change(p => p with { Fields = p.Fields.SetItem(index, updated) });
        Touched.Fields.Add(id);
    }

    /// <summary>Removes a field and every card's value for it. Undo brings both back.</summary>
    public void RemoveField(FieldId id)
    {
        var index = IndexOfField(id);
        var cards = Project.Cards;
        ImmutableSortedDictionary<CardId, Card>.Builder? builder = null; // only if some card has a value
        foreach (var (cardId, card) in cards)
        {
            if (card.Values.ContainsKey(id))
            {
                builder ??= cards.ToBuilder();
                builder[cardId] = card with { Values = card.Values.Remove(id) };
                Touched.Cards.Add(cardId);
            }
        }

        Change(p => p with
        {
            Fields = p.Fields.RemoveAt(index),
            Cards = builder?.ToImmutable() ?? p.Cards,
        });
        Touched.Fields.Add(id);
        Touched.FieldOrder = true;
    }

    /// <summary>Moves a field to <paramref name="index"/> in the field order.</summary>
    public void MoveField(FieldId id, int index)
    {
        var from = IndexOfField(id);
        var to = Math.Clamp(index, 0, Project.Fields.Count - 1);
        if (from == to)
        {
            return;
        }

        var field = Project.Fields[from];
        Change(p => p with { Fields = p.Fields.RemoveAt(from).Insert(to, field) });
        Touched.FieldOrder = true;
    }

    // ---- Sets ----

    /// <summary>Adds a set at <paramref name="index"/>, or at the end.</summary>
    public void AddSet(CardSet set, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        if (Project.FindSet(set.Id) is not null)
        {
            throw new InvalidOperationException($"The project already has a set with ID {set.Id}.");
        }

        Change(p => p with { Sets = p.Sets.Insert(InsertionIndex(index, p.Sets.Count), set) });
        Touched.Sets.Add(set.Id);
        Touched.SetOrder = true;
    }

    /// <summary>Replaces a set with a changed copy (new name or card size). Its ID cannot change.</summary>
    public void UpdateSet(SetId id, Func<CardSet, CardSet> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var index = IndexOfSet(id);
        var old = Project.Sets[index];
        var updated = change(old) ?? throw new InvalidOperationException("A set update returned nothing.");
        if (ReferenceEquals(updated, old))
        {
            return;
        }

        if (updated.Id != id)
        {
            throw new InvalidOperationException("A set's ID never changes.");
        }

        Change(p => p with { Sets = p.Sets.SetItem(index, updated) });
        Touched.Sets.Add(id);
    }

    /// <summary>Removes a set. Its cards must have been moved or deleted by the end of the transaction.</summary>
    public void RemoveSet(SetId id)
    {
        var index = IndexOfSet(id);
        Change(p => p with { Sets = p.Sets.RemoveAt(index) });
        Touched.Sets.Add(id);
        Touched.SetOrder = true;
    }

    /// <summary>Moves a set to <paramref name="index"/> in the set order.</summary>
    public void MoveSet(SetId id, int index)
    {
        var from = IndexOfSet(id);
        var to = Math.Clamp(index, 0, Project.Sets.Count - 1);
        if (from == to)
        {
            return;
        }

        var set = Project.Sets[from];
        Change(p => p with { Sets = p.Sets.RemoveAt(from).Insert(to, set) });
        Touched.SetOrder = true;
    }

    // ---- Cards ----

    public void AddCard(Card card)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (Project.Cards.ContainsKey(card.Id))
        {
            throw new InvalidOperationException($"The project already has a card with ID {card.Id}.");
        }

        Change(p => p with { Cards = p.Cards.Add(card.Id, card) });
        Touched.Cards.Add(card.Id);
    }

    /// <summary>Replaces a card with a changed copy. Its ID cannot change.</summary>
    public void UpdateCard(CardId id, Func<Card, Card> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var old = Project.FindCard(id) ?? throw new InvalidOperationException($"There is no card with ID {id}.");
        var updated = change(old) ?? throw new InvalidOperationException("A card update returned nothing.");
        if (ReferenceEquals(updated, old))
        {
            return;
        }

        if (updated.Id != id)
        {
            throw new InvalidOperationException("A card's ID never changes.");
        }

        Change(p => p with { Cards = p.Cards.SetItem(id, updated) });
        Touched.Cards.Add(id);
    }

    /// <summary>Sets one card's value for one field; <see langword="null"/> clears it. An equal value changes nothing.</summary>
    public void SetValue(CardId card, FieldId field, FieldValue? value) => UpdateCard(card, c =>
    {
        var old = c.ValueOf(field);
        return Equals(old, value) ? c
            : value is null ? c with { Values = c.Values.Remove(field) }
            : c with { Values = c.Values.SetItem(field, value) };
    });

    public void RemoveCard(CardId id)
    {
        if (!Project.Cards.ContainsKey(id))
        {
            throw new InvalidOperationException($"There is no card with ID {id}.");
        }

        Change(p => p with { Cards = p.Cards.Remove(id) });
        Touched.Cards.Add(id);
    }

    // ---- Finishing ----

    /// <summary>Checks the rules that span changes and ends the transaction. Throws if a rule is broken.</summary>
    internal Project Finish()
    {
        EnsureOpen();
        _finished = true;
        Validate();
        return Project;
    }

    /// <summary>Ends the transaction without applying it, e.g. because the change threw.</summary>
    internal void Abandon() => _finished = true;

    private void Validate()
    {
        var end = Project;

        // A removed set must not leave cards behind.
        var removedSets = Touched.Sets.Where(id => end.FindSet(id) is null).ToHashSet();

        // A field whose type changed must not leave values of the old kind behind.
        var retypedFields = Touched.Fields
            .Where(id => _start.FindField(id) is { } before && end.FindField(id) is { } after && before.Type != after.Type)
            .ToHashSet();

        IEnumerable<Card> toCheck = Touched.Cards.Select(end.FindCard).OfType<Card>();
        if (removedSets.Count > 0 || retypedFields.Count > 0)
        {
            toCheck = end.Cards.Values; // rare, structural edits: check every card
        }

        var fields = end.Fields.ToDictionary(f => f.Id);
        var sets = end.Sets.Select(s => s.Id).ToHashSet();
        foreach (var card in toCheck)
        {
            if (!sets.Contains(card.SetId))
            {
                throw new InvalidOperationException($"Card {card.Id} belongs to set {card.SetId}, which the project does not have.");
            }

            foreach (var (fieldId, value) in card.Values)
            {
                if (!fields.TryGetValue(fieldId, out var field))
                {
                    throw new InvalidOperationException($"Card {card.Id} has a value for field {fieldId}, which the project does not have.");
                }

                if (value is null || !value.Fits(field.Type))
                {
                    throw new InvalidOperationException($"Card {card.Id} has a {value?.GetType().Name ?? "missing value"} for the {field.Type} field \"{field.Name}\".");
                }
            }
        }
    }

    private void Change(Func<Project, Project> change)
    {
        EnsureOpen();
        Project = change(Project);
    }

    private void EnsureOpen()
    {
        if (_finished)
        {
            throw new InvalidOperationException("This transaction has ended; make changes inside the edit that created it.");
        }
    }

    private int IndexOfField(FieldId id)
    {
        EnsureOpen();
        var index = Project.Fields.FindIndex(f => f.Id == id);
        return index >= 0 ? index : throw new InvalidOperationException($"There is no field with ID {id}.");
    }

    private int IndexOfSet(SetId id)
    {
        EnsureOpen();
        var index = Project.Sets.FindIndex(s => s.Id == id);
        return index >= 0 ? index : throw new InvalidOperationException($"There is no set with ID {id}.");
    }

    private static int InsertionIndex(int? index, int count) => index is { } i ? Math.Clamp(i, 0, count) : count;
}
