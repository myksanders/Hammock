using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Conversion;
using Hammock.Model.Templates;

namespace Hammock.App.ViewModels;

/// <summary>One field of the Card data panel, with what the preview card holds in it.</summary>
internal sealed record CardDataRow(FieldId Id, string Name, string Value, bool IsEmpty);

/// <summary>
/// Something a card field can do for a layer it is dropped on, e.g. "Fill colour from Element": an item of the menu
/// that opens at the drop. An item with <see cref="Children"/> opens a submenu instead.
/// </summary>
internal sealed class FieldAction(string label, Action? act = null, IReadOnlyList<FieldAction>? children = null)
{
    public string Label { get; } = label;

    public IRelayCommand? Command { get; } = act is null ? null : new RelayCommand(act);

    public IReadOnlyList<FieldAction> Children { get; } = children ?? [];
}

/// <summary>
/// The Card data panel (ADR 0027): the project's fields with the preview card's values. A field dragged onto a
/// layer offers what it can do there (show its words, colour the fill, show the layer only for some values…);
/// dropped on an empty part of the card it makes a text frame showing it. A click puts it in the selected text frame.
/// </summary>
internal sealed partial class CardDataViewModel(DesignViewModel design) : ObservableObject
{
    public ObservableCollection<CardDataRow> Fields { get; } = [];

    public bool HasFields => Fields.Count > 0;

    private Project Current => design.Owner.Document.Current;

    /// <summary>Brings the list up to date with the fields and the preview card.</summary>
    public void Refresh()
    {
        var card = design.PreviewCard is { } p && Current.Cards.TryGetValue(p.Id, out var c) ? c : null;
        var rows = Current.Schema.Fields.Select(f =>
        {
            var value = card?.Get(f.Id);
            return new CardDataRow(f.Id, f.Name, value is null ? Strings.CardData_EmptyValue : OneLine(Wording.Of(value)), value is null);
        }).ToList();
        if (!rows.SequenceEqual(Fields))
        {
            Fields.Clear();
            foreach (var row in rows)
            {
                Fields.Add(row);
            }

            OnPropertyChanged(nameof(HasFields));
        }
    }

    /// <summary>
    /// What <paramref name="field"/> can do for <paramref name="layer"/>, or, with no layer, for an empty part of
    /// the card at <paramref name="at"/>. The first item names the layer and does nothing.
    /// </summary>
    public IReadOnlyList<FieldAction> UsesOn(LayerId? layer, FieldId field, PointD at)
    {
        if (design.Session is not { } session || Current.Schema.Find(field) is not { } def)
        {
            return [];
        }

        if (layer is null || session.Template.FindLayer(layer.Value) is not { } target)
        {
            return [new FieldAction(Wording.Format(Strings.CardData_NewText, def.Name), () => NewText(at, def))];
        }

        var uses = new List<FieldAction> { new(target.Name) };
        if (target is TextLayer frame)
        {
            var paragraph = design.Text.ParagraphOf(frame);
            var words = frame.Paragraphs[paragraph].Content;
            uses.Add(new FieldAction(Wording.Format(Strings.CardData_ShowWords, def.Name), () => SetWords(frame.Id, paragraph, [new FieldText(def.Id)])));
            if (!words.IsEmpty)
            {
                uses.Add(new FieldAction(Wording.Format(Strings.CardData_AddWords, def.Name), () => SetWords(frame.Id, paragraph, Appended(words, def.Id))));
            }
        }

        foreach (var property in Binding.PropertiesOf(target).Where(p => Binding.Accepts(p, def.Type)))
        {
            uses.Add(new FieldAction(Wording.Format(PropertyText(property), def.Name), () => Bind(target.Id, property, def.Id)));
        }

        uses.Add(new FieldAction(Wording.Format(Strings.CardData_ShowWhenValue, def.Name), () => ShowWhen(target.Id, new Clause(def.Id, Test.IsNotEmpty, []))));
        var values = def.Type switch
        {
            FieldType.Choice or FieldType.MultiChoice => def.Choices.Select(choice => (Label: choice, Value: (FieldValue)new ChoiceValue(choice))).ToList(),
            FieldType.YesNo => [(Strings.Yes, new YesNoValue(true)), (Strings.No, new YesNoValue(false))],
            _ => [],
        };
        if (values.Count > 0)
        {
            var test = def.Type == FieldType.MultiChoice ? Test.Contains : Test.Is;
            uses.Add(new FieldAction(
                Wording.Format(def.Type == FieldType.MultiChoice ? Strings.CardData_ShowWhenHas : Strings.CardData_ShowWhenIs, def.Name),
                children: [.. values.Select(v => new FieldAction(v.Label, () => ShowWhen(target.Id, new Clause(def.Id, test, [v.Value]))))]));
        }

        return uses;
    }

    /// <summary>A click on a field: adds it to the words of the one selected text frame (its paragraph chosen in the Text panel).</summary>
    [RelayCommand]
    private void Insert(CardDataRow? row)
    {
        if (row is not null && design.Session is { Selection: [var only] } session && session.Template.FindLayer(only) is TextLayer frame)
        {
            var paragraph = design.Text.ParagraphOf(frame);
            SetWords(frame.Id, paragraph, Appended(frame.Paragraphs[paragraph].Content, row.Id));
        }
    }

    /// <summary>How a field is written in a text frame's words: its name in braces.</summary>
    public string Placeholder(FieldId field) => TextContent.Format([new FieldText(field)], Current.Schema);

    private static ValueList<TextPart> Appended(ValueList<TextPart> content, FieldId field) =>
        content.IsEmpty ? [new FieldText(field)] : content.Add(new LiteralText(" ")).Add(new FieldText(field));

    private void SetWords(LayerId frame, int paragraph, ValueList<TextPart> words) => design.Do(() =>
    {
        design.Session!.Select([frame]);
        design.Session.SetTextContent(words, paragraph);
    });

    private void Bind(LayerId layer, BoundProperty property, FieldId field) => design.Do(() =>
    {
        design.Session!.Select([layer]);
        design.Owner.Session.Templates.Bind(design.Session.TemplateId, layer, property, field);
    });

    private void ShowWhen(LayerId layer, Clause clause) => design.Do(() =>
    {
        design.Session!.Select([layer]);
        design.Owner.Session.Templates.ShowWhen(design.Session.TemplateId, layer, Condition.Where(clause));
    });

    private void NewText(PointD at, FieldDef field) => design.Do(() => design.Session!.AddText(at, field.Name, [new FieldText(field.Id)]));

    private static string PropertyText(BoundProperty property) => property switch
    {
        BoundProperty.Opacity => Strings.CardData_Opacity,
        BoundProperty.Fill => Strings.CardData_Fill,
        BoundProperty.StrokeColour => Strings.CardData_Outline,
        _ => Strings.CardData_TextColour,
    };

    private static string OneLine(string text) => text.ReplaceLineEndings(" ");
}
