using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Services.Snapshots;

namespace Hammock.App.ViewModels;

/// <summary>Snapshot wording: suggested messages and the history's change lists.</summary>
internal static class SnapshotText
{
    /// <summary>
    /// A suggested message for a new snapshot, e.g. "Edited 4 cards; added field Cooldown". With no snapshot yet
    /// (<paramref name="changes"/> null) it says it is the first.
    /// </summary>
    public static string Suggest(ChangeSummary? changes, Project current)
    {
        if (changes is null)
        {
            return Wording.Format(Strings.Snapshot_First, Wording.Cards(current.Cards.Count));
        }

        List<string> parts = [];
        Add(parts, changes.CardsAdded, Strings.Sum_CardsAdded);
        Add(parts, changes.CardsEdited, Strings.Sum_CardsEdited);
        Add(parts, changes.CardsRemoved, Strings.Sum_CardsRemoved);
        Names(parts, changes.FieldsAdded, Strings.Sum_FieldAdded, Strings.Sum_FieldsAdded);
        Names(parts, changes.FieldsRemoved, Strings.Sum_FieldRemoved, Strings.Sum_FieldsRemoved);
        parts.AddRange(changes.FieldsRenamed.Select(r => Wording.Format(Strings.Sum_FieldRenamed, r.From, r.To)));
        Names(parts, changes.FieldsOtherwiseChanged, Strings.Sum_FieldChanged, Strings.Sum_FieldsChanged);
        if (changes.FieldsReordered)
        {
            parts.Add(Strings.Sum_FieldsReordered);
        }

        Names(parts, changes.SetsAdded, Strings.Sum_SetAdded, Strings.Sum_SetsAdded);
        Names(parts, changes.SetsRemoved, Strings.Sum_SetRemoved, Strings.Sum_SetsRemoved);
        parts.AddRange(changes.SetsRenamed.Select(r => Wording.Format(Strings.Sum_SetRenamed, r.From, r.To)));
        Names(parts, changes.SetsResized, Strings.Sum_SetResized, Strings.Sum_SetResized);
        Names(parts, changes.SetsRetemplated, Strings.Sum_SetRetemplated, Strings.Sum_SetRetemplated);
        Names(parts, changes.TemplatesAdded, Strings.Sum_TemplateAdded, Strings.Sum_TemplatesAdded);
        Names(parts, changes.TemplatesRemoved, Strings.Sum_TemplateRemoved, Strings.Sum_TemplatesRemoved);
        parts.AddRange(changes.TemplatesRenamed.Select(r => Wording.Format(Strings.Sum_TemplateRenamed, r.From, r.To)));
        Names(parts, changes.TemplatesEdited, Strings.Sum_TemplateEdited, Strings.Sum_TemplatesEdited);
        Names(parts, changes.SwatchesAdded, Strings.Sum_SwatchAdded, Strings.Sum_SwatchesAdded);
        Names(parts, changes.SwatchesRemoved, Strings.Sum_SwatchRemoved, Strings.Sum_SwatchesRemoved);
        parts.AddRange(changes.SwatchesRenamed.Select(r => Wording.Format(Strings.Sum_SwatchRenamed, r.From, r.To)));
        Names(parts, changes.SwatchesRecoloured, Strings.Sum_SwatchRecoloured, Strings.Sum_SwatchesRecoloured);
        if (changes.SwatchesReordered)
        {
            parts.Add(Strings.Sum_SwatchesReordered);
        }

        if (changes.ArtFolderChanged)
        {
            parts.Add(Strings.Sum_ArtFolderChanged);
        }

        if (changes.ArtPatternChanged)
        {
            parts.Add(Strings.Sum_ArtPatternChanged);
        }

        if (changes.ParagraphStylesChanged)
        {
            parts.Add(Strings.Sum_ParagraphStylesChanged);
        }

        if (changes.SymbolsChanged)
        {
            parts.Add(Strings.Sum_SymbolsChanged);
        }

        if (changes.KeywordsChanged)
        {
            parts.Add(Strings.Sum_KeywordsChanged);
        }

        if (changes.TextRulesChanged)
        {
            parts.Add(Strings.Sum_TextRulesChanged);
        }

        if (changes.PrintSetupsChanged)
        {
            parts.Add(Strings.Sum_PrintSetupsChanged);
        }

        if (changes.LightChanged)
        {
            parts.Add(Strings.Sum_LightChanged);
        }

        if (changes.FinishesChanged)
        {
            parts.Add(Strings.Sum_FinishesChanged);
        }

        if (changes.ProjectRenamed is { } p)
        {
            parts.Add(Wording.Format(Strings.Sum_ProjectRenamed, p.To));
        }

        return Capitalize(string.Join(Strings.Snapshot_Separator, parts));
    }

    /// <summary>What a snapshot changed, for the history list: "3 cards added · 1 card edited".</summary>
    public static string Describe(SnapshotChanges changes)
    {
        if (changes.IsFirst)
        {
            return Wording.Format(Strings.History_First, Wording.Cards(changes.CardsAdded));
        }

        List<string> parts = [];
        Add(parts, changes.CardsAdded, Strings.History_CardsAdded);
        Add(parts, changes.CardsChanged, Strings.History_CardsEdited);
        Add(parts, changes.CardsRemoved, Strings.History_CardsRemoved);
        if (changes.FieldsChanged)
        {
            parts.Add(Strings.History_FieldsChanged);
        }

        if (changes.TemplatesChanged)
        {
            parts.Add(Strings.History_TemplatesChanged);
        }

        if (changes.ProjectChanged)
        {
            parts.Add(Strings.History_ProjectChanged);
        }

        if (changes.FilesChanged)
        {
            parts.Add(Strings.History_FilesChanged);
        }

        return string.Join(Strings.History_Separator, parts);
    }

    private static void Add(List<string> parts, int cards, string format)
    {
        if (cards > 0)
        {
            parts.Add(Wording.Format(format, Wording.Cards(cards)));
        }
    }

    private static void Names(List<string> parts, IReadOnlyCollection<string> names, string one, string many)
    {
        if (names.Count > 0)
        {
            parts.Add(Wording.Format(names.Count == 1 ? one : many, Wording.List(names)));
        }
    }

    private static string Capitalize(string text) =>
        text.Length == 0 ? text : char.ToUpper(text[0], Wording.Culture) + text[1..];
}
