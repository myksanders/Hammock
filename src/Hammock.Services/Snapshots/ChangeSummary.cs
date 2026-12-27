using System.Collections.Immutable;
using Hammock.Model;
using Hammock.Model.Editing;

namespace Hammock.Services.Snapshots;

/// <summary>A field or set that was renamed.</summary>
public sealed record Rename(string From, string To);

/// <summary>
/// What changed between two versions of a project, in the terms a person thinks in: cards added, edited and
/// removed; fields, sets and templates by name. The app turns it into words, e.g. a snapshot's suggested message.
/// </summary>
public sealed record ChangeSummary(
    int CardsAdded,
    int CardsEdited,
    int CardsRemoved,
    ImmutableArray<string> FieldsAdded,
    ImmutableArray<string> FieldsRemoved,
    ImmutableArray<Rename> FieldsRenamed,
    ImmutableArray<string> FieldsOtherwiseChanged,
    bool FieldsReordered,
    ImmutableArray<string> SetsAdded,
    ImmutableArray<string> SetsRemoved,
    ImmutableArray<Rename> SetsRenamed,
    ImmutableArray<string> SetsResized,
    ImmutableArray<string> SetsRetemplated,
    ImmutableArray<string> TemplatesAdded,
    ImmutableArray<string> TemplatesRemoved,
    ImmutableArray<Rename> TemplatesRenamed,
    ImmutableArray<string> TemplatesEdited,
    ImmutableArray<string> SwatchesAdded,
    ImmutableArray<string> SwatchesRemoved,
    ImmutableArray<Rename> SwatchesRenamed,
    ImmutableArray<string> SwatchesRecoloured,
    bool SwatchesReordered,
    Rename? ProjectRenamed,
    bool ArtFolderChanged = false,
    bool ArtPatternChanged = false,
    bool ParagraphStylesChanged = false,
    bool SymbolsChanged = false,
    bool KeywordsChanged = false,
    bool TextRulesChanged = false,
    bool PrintSetupsChanged = false,
    bool LightChanged = false,
    bool FinishesChanged = false)
{
    public bool IsEmpty =>
        CardsAdded + CardsEdited + CardsRemoved == 0 && FieldsAdded.IsEmpty && FieldsRemoved.IsEmpty && FieldsRenamed.IsEmpty
        && FieldsOtherwiseChanged.IsEmpty && !FieldsReordered && SetsAdded.IsEmpty && SetsRemoved.IsEmpty && SetsRenamed.IsEmpty
        && SetsResized.IsEmpty && SetsRetemplated.IsEmpty && TemplatesAdded.IsEmpty && TemplatesRemoved.IsEmpty
        && TemplatesRenamed.IsEmpty && TemplatesEdited.IsEmpty && SwatchesAdded.IsEmpty && SwatchesRemoved.IsEmpty
        && SwatchesRenamed.IsEmpty && SwatchesRecoloured.IsEmpty && !SwatchesReordered && ProjectRenamed is null
        && !ArtFolderChanged && !ArtPatternChanged && !ParagraphStylesChanged && !SymbolsChanged && !KeywordsChanged && !TextRulesChanged && !PrintSetupsChanged && !LightChanged && !FinishesChanged;

    /// <summary>
    /// Summarizes the difference between <paramref name="before"/> and <paramref name="after"/>. Cards that only
    /// lost a value because its field was removed count under the field, not as edited cards.
    /// </summary>
    public static ChangeSummary Between(Project before, Project after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var changes = ChangeSet.Compare(before, after);
        var removedFields = changes.Fields.Removed.ToHashSet();
        var edited = changes.Cards.Changed.Count(id => !OnlyLostRemovedFields(before.Cards[id], after.Cards[id], removedFields));

        List<Rename> fieldRenames = [], setRenames = [];
        List<string> fieldOther = [], setResized = [], setRetemplated = [];
        foreach (var id in changes.Fields.Changed)
        {
            var (b, a) = (before.Schema.Find(id)!, after.Schema.Find(id)!);
            if (b.Name != a.Name)
            {
                fieldRenames.Add(new Rename(b.Name, a.Name));
            }

            if (b.Type != a.Type || !b.Choices.SequenceEqual(a.Choices))
            {
                fieldOther.Add(a.Name);
            }
        }

        foreach (var id in changes.Sets.Changed)
        {
            var (b, a) = (before.FindSet(id)!, after.FindSet(id)!);
            if (b.Name != a.Name)
            {
                setRenames.Add(new Rename(b.Name, a.Name));
            }

            if (b.CardSize != a.CardSize)
            {
                setResized.Add(a.Name);
            }

            if (b.Template != a.Template || b.TemplateRules != a.TemplateRules)
            {
                setRetemplated.Add(a.Name);
            }
        }

        List<Rename> templateRenames = [];
        List<string> templateEdits = [];
        foreach (var id in changes.Templates.Changed)
        {
            var (b, a) = (before.Templates[id], after.Templates[id]);
            if (b.Name != a.Name)
            {
                templateRenames.Add(new Rename(b.Name, a.Name));
            }

            if (b with { Name = a.Name } != a)
            {
                templateEdits.Add(a.Name);
            }
        }

        var beforeSwatches = before.Swatches.ToDictionary(s => s.Id);
        var afterSwatches = after.Swatches.ToDictionary(s => s.Id);
        List<Rename> swatchRenames = [];
        List<string> swatchRecolours = [];
        foreach (var a in after.Swatches)
        {
            if (beforeSwatches.TryGetValue(a.Id, out var b))
            {
                if (b.Name != a.Name)
                {
                    swatchRenames.Add(new Rename(b.Name, a.Name));
                }

                if (b.Colour != a.Colour)
                {
                    swatchRecolours.Add(a.Name);
                }
            }
        }

        var kept = before.Swatches.Where(s => afterSwatches.ContainsKey(s.Id)).Select(s => s.Id);
        var reordered = !kept.SequenceEqual(after.Swatches.Where(s => beforeSwatches.ContainsKey(s.Id)).Select(s => s.Id));

        return new ChangeSummary(
            changes.Cards.Added.Length,
            edited,
            changes.Cards.Removed.Length,
            [.. Ordered(after.Schema.Fields, changes.Fields.Added, f => f.Id, f => f.Name)],
            [.. Ordered(before.Schema.Fields, changes.Fields.Removed, f => f.Id, f => f.Name)],
            [.. fieldRenames],
            [.. fieldOther],
            changes.FieldOrderChanged,
            [.. Ordered(after.Sets, changes.Sets.Added, s => s.Id, s => s.Name)],
            [.. Ordered(before.Sets, changes.Sets.Removed, s => s.Id, s => s.Name)],
            [.. setRenames],
            [.. setResized],
            [.. setRetemplated],
            [.. Ordered(after.Templates.Values, changes.Templates.Added, t => t.Id, t => t.Name)],
            [.. Ordered(before.Templates.Values, changes.Templates.Removed, t => t.Id, t => t.Name)],
            [.. templateRenames],
            [.. templateEdits],
            [.. after.Swatches.Where(s => !beforeSwatches.ContainsKey(s.Id)).Select(s => s.Name)],
            [.. before.Swatches.Where(s => !afterSwatches.ContainsKey(s.Id)).Select(s => s.Name)],
            [.. swatchRenames],
            [.. swatchRecolours],
            reordered,
            before.Name != after.Name ? new Rename(before.Name, after.Name) : null,
            before.Art.Folder != after.Art.Folder,
            !before.Art.Pattern.Equals(after.Art.Pattern),
            changes.ParagraphStylesChanged,
            changes.SymbolsChanged,
            changes.KeywordsChanged,
            changes.TextRulesChanged,
            changes.PrintSetupsChanged,
            changes.LightChanged,
            changes.FinishesChanged);
    }

    private static bool OnlyLostRemovedFields(Card before, Card after, HashSet<FieldId> removed) =>
        before.Set == after.Set
        && Equals(before.Art, after.Art)
        && after.Values.All(kv => before.Values.TryGetValue(kv.Key, out var v) && v.Equals(kv.Value))
        && before.Values.Keys.Where(k => !after.Values.ContainsKey(k)).All(removed.Contains);

    // Names in the order they appear in the project, not in ID order.
    private static IEnumerable<string> Ordered<T, TId>(IEnumerable<T> items, ImmutableArray<TId> ids, Func<T, TId> id, Func<T, string> name)
    {
        var wanted = ids.ToHashSet();
        return items.Where(i => wanted.Contains(id(i))).Select(name);
    }
}
