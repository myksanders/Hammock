using System.Collections.Immutable;
using Hammock.Model.Templates;

namespace Hammock.Model.Editing;

/// <summary>Why a change was published.</summary>
public enum ChangeKind
{
    /// <summary>A new edit (a plain edit, or a gesture's first update).</summary>
    Edit,

    /// <summary>An edit was undone.</summary>
    Undo,

    /// <summary>An undone edit was done again.</summary>
    Redo,

    /// <summary>A live update while a gesture (a drag, a slider) is in progress.</summary>
    GestureUpdate,

    /// <summary>A gesture was cancelled and its updates reverted.</summary>
    GestureCancel,
}

/// <summary>The keys of one kind of item that were added, changed or removed, each list sorted.</summary>
public sealed record KeyChanges<T>(ImmutableArray<T> Added, ImmutableArray<T> Changed, ImmutableArray<T> Removed)
    where T : IEquatable<T>
{
    public bool IsEmpty => Added.IsEmpty && Changed.IsEmpty && Removed.IsEmpty;

    /// <summary>The same change seen backwards: what was added is removed and vice versa.</summary>
    public KeyChanges<T> Inverse() => new(Removed, Changed, Added);

    public bool Equals(KeyChanges<T>? other) =>
        other is not null && Added.SequenceEqual(other.Added) && Changed.SequenceEqual(other.Changed) && Removed.SequenceEqual(other.Removed);

    public override int GetHashCode() => HashCode.Combine(Added.Length, Changed.Length, Removed.Length);
}

/// <summary>
/// Exactly what one published change did, so views refresh only what changed (a list redraws three rows, not
/// three hundred). Built by comparing, for each key an edit touched, the item before with the item after, so
/// an edit that adds a card and then removes it again changes nothing.
/// </summary>
public sealed record ChangeSet(
    string Label,
    ChangeKind Kind,
    Project Before,
    Project After,
    KeyChanges<CardId> Cards,
    KeyChanges<FieldId> Fields,
    KeyChanges<SetId> Sets,
    KeyChanges<TemplateId> Templates,
    bool FieldOrderChanged,
    bool SetOrderChanged,
    bool ProjectChanged,
    bool SwatchesChanged = false,
    bool ArtSourceChanged = false,
    bool ParagraphStylesChanged = false,
    bool SymbolsChanged = false,
    bool KeywordsChanged = false,
    bool TextRulesChanged = false,
    bool PrintSetupsChanged = false,
    bool LightChanged = false,
    bool FinishesChanged = false)
{
    /// <summary>The document's revision after this change; 0 until the document publishes it.</summary>
    public long Revision { get; init; }

    public bool IsEmpty =>
        Cards.IsEmpty && Fields.IsEmpty && Sets.IsEmpty && Templates.IsEmpty && !FieldOrderChanged && !SetOrderChanged && !ProjectChanged && !SwatchesChanged && !ArtSourceChanged && !ParagraphStylesChanged && !SymbolsChanged && !KeywordsChanged && !TextRulesChanged && !PrintSetupsChanged && !LightChanged && !FinishesChanged;

    /// <summary>The change that takes <see cref="After"/> back to <see cref="Before"/>.</summary>
    public ChangeSet Inverse(ChangeKind kind) => new(
        Label, kind, After, Before, Cards.Inverse(), Fields.Inverse(), Sets.Inverse(), Templates.Inverse(), FieldOrderChanged, SetOrderChanged, ProjectChanged, SwatchesChanged, ArtSourceChanged, ParagraphStylesChanged, SymbolsChanged, KeywordsChanged, TextRulesChanged, PrintSetupsChanged, LightChanged, FinishesChanged);

    /// <summary>Compares <paramref name="before"/> and <paramref name="after"/> at the keys in <paramref name="touched"/>.</summary>
    public static ChangeSet Between(string label, ChangeKind kind, Project before, Project after, Touched touched)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(touched);

        var cards = Diff(touched.Cards, id => before.Cards.GetValueOrDefault(id), id => after.Cards.GetValueOrDefault(id));
        var fields = Diff(touched.Fields, before.Schema.Find, after.Schema.Find);
        var sets = Diff(touched.Sets, before.FindSet, after.FindSet);
        var templates = Diff(touched.Templates, before.FindTemplate, after.FindTemplate);
        var fieldOrder = OrderChanged(before.Schema.Fields.Select(f => f.Id), after.Schema.Fields.Select(f => f.Id));
        var setOrder = OrderChanged(before.Sets.Select(s => s.Id), after.Sets.Select(s => s.Id));
        return new(label, kind, before, after, cards, fields, sets, templates, fieldOrder, setOrder, before.Name != after.Name,
            !ReferenceEquals(before.Swatches, after.Swatches) && !before.Swatches.SequenceEqual(after.Swatches), !before.Art.Equals(after.Art),
            !ReferenceEquals(before.ParagraphStyles, after.ParagraphStyles) && !before.ParagraphStyles.SequenceEqual(after.ParagraphStyles),
            !ReferenceEquals(before.Symbols, after.Symbols) && !before.Symbols.SequenceEqual(after.Symbols),
            (!ReferenceEquals(before.Keywords, after.Keywords) && !before.Keywords.SequenceEqual(after.Keywords)) || !before.ReminderStyle.Equals(after.ReminderStyle),
            !ReferenceEquals(before.TextRules, after.TextRules) && !before.TextRules.SequenceEqual(after.TextRules),
            !ReferenceEquals(before.PrintSetups, after.PrintSetups) && !before.PrintSetups.SequenceEqual(after.PrintSetups),
            before.Light != after.Light,
            before.Finishes != after.Finishes);
    }

    /// <summary>Everything that differs between two whole projects (e.g. a snapshot and the current project).</summary>
    public static ChangeSet Compare(Project before, Project after) =>
        Between("", ChangeKind.Edit, before, after, Touched.Everything(before, after));

    private static KeyChanges<TKey> Diff<TKey, TItem>(IEnumerable<TKey> keys, Func<TKey, TItem?> before, Func<TKey, TItem?> after)
        where TKey : IEquatable<TKey>, IComparable<TKey>
        where TItem : class
    {
        List<TKey> added = [], changed = [], removed = [];
        foreach (var key in keys)
        {
            var (b, a) = (before(key), after(key));
            switch (b, a)
            {
                case (null, null):
                    break;
                case (null, _):
                    added.Add(key);
                    break;
                case (_, null):
                    removed.Add(key);
                    break;
                default:
                    if (!ReferenceEquals(a, b) && !a.Equals(b))
                    {
                        changed.Add(key);
                    }

                    break;
            }
        }

        if (added.Count + changed.Count + removed.Count == 0)
        {
            return new([], [], []);
        }

        added.Sort();
        changed.Sort();
        removed.Sort();
        return new([.. added], [.. changed], [.. removed]);
    }

    // True when items present both before and after appear in a different order. Additions and removals on
    // their own are not order changes.
    private static bool OrderChanged<TKey>(IEnumerable<TKey> before, IEnumerable<TKey> after)
    {
        var b = before.ToList();
        var a = after.ToList();
        var inBoth = b.Intersect(a).ToHashSet();
        return !b.Where(inBoth.Contains).SequenceEqual(a.Where(inBoth.Contains));
    }
}
