using CommunityToolkit.Mvvm.ComponentModel;
using Hammock.App.Drawing;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Editing;

namespace Hammock.App.ViewModels;

/// <summary>A field the edit box can switch to.</summary>
internal sealed record TextFieldChoice(FieldId Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>
/// Editing a card's text in place (Phase 3 step 6, the lead's choices of 2026-12-21): a box under the double-clicked
/// frame shows the field's text as stored, Markdown and <c>{Symbol}</c> braces included, while the card is drawn with
/// what is typed (<see cref="Preview"/>). Finishing makes one undoable edit; cancelling changes nothing.
/// </summary>
internal sealed partial class CardTextEditor : ObservableObject
{
    private readonly ProjectViewModel _project;
    private string _stored;
    private bool _loading;

    private CardTextEditor(ProjectViewModel project, TextTarget target, RectD frame)
    {
        _project = project;
        Card = target.Card;
        Frame = frame;
        var schema = project.Document.Current.Schema;
        Fields = [.. target.Fields.Select(id => new TextFieldChoice(id, schema.Find(id)?.Name ?? string.Empty))];
        _stored = string.Empty;
        _field = Fields.First(f => f.Id == target.Field);
        Load();
    }

    /// <summary>The card being edited.</summary>
    public CardId Card { get; }

    /// <summary>The frame's box on the card, in points: where the edit box goes.</summary>
    public RectD Frame { get; }

    /// <summary>The frame's fields that can be typed in; the box offers a choice when there are several.</summary>
    public IReadOnlyList<TextFieldChoice> Fields { get; }

    public bool HasChoice => Fields.Count > 1;

    /// <summary>The field being edited.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMultiline))]
    private TextFieldChoice _field;

    /// <summary>The text as typed: Markdown and braces, as the card data holds it.</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>Whether Enter starts a new line; in a one-line field it finishes.</summary>
    public bool IsMultiline => _project.Document.Current.Schema.Find(Field.Id)?.Type == FieldType.MultilineText;

    /// <summary>What is typed changed, and the card should be drawn again.</summary>
    public event EventHandler? Changed;

    /// <summary>Editing finished or was cancelled.</summary>
    public event EventHandler? Ended;

    /// <summary>
    /// Starts editing the text under <paramref name="point"/> (card points) of <paramref name="card"/>, drawn with
    /// <paramref name="template"/> as <paramref name="sources"/> laid it out. Null, saying why, when nothing there can be
    /// typed in.
    /// </summary>
    public static CardTextEditor? At(ProjectViewModel project, Template template, Card card, CardSources sources, PointD point)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(sources);
        foreach (var (placed, set) in sources.Frames.Reverse())
        {
            if (placed.Text.Layer is not { } layer || placed.Placement.Invert() is not { } back)
            {
                continue;
            }

            var local = back.Apply(point);
            var (w, h) = (placed.Text.Width.Points, placed.Text.Height.Points);
            if (local.X < 0 || local.Y < 0 || local.X > w || local.Y > h)
            {
                continue;
            }

            if (CardTextTargets.At(project.Document.Current, template, card, layer, set.ParagraphAt(Length.From(local.Y, LengthUnit.Point))) is not { } target)
            {
                project.ShowError(Resources.Strings.CardText_NothingToType);
                return null;
            }

            return new CardTextEditor(project, target, Bounds(placed.Placement, w, h));
        }

        return null;
    }

    /// <summary>The card as drawn while editing: with what is typed in the field.</summary>
    public Card Preview(Card card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return card.Id == Card ? card.With(Field.Id, Value(Text)) : card;
    }

    /// <summary>Keeps what was typed, as one edit, and ends.</summary>
    public void Finish()
    {
        Keep();
        Ended?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Ends without changing the card.</summary>
    public void Cancel()
    {
        Text = _stored;
        Ended?.Invoke(this, EventArgs.Empty);
    }

    partial void OnFieldChanged(TextFieldChoice? oldValue, TextFieldChoice newValue)
    {
        if (_loading || oldValue is null)
        {
            return;
        }

        // What was typed in the field left behind is kept; then the new field's text shows.
        Keep(oldValue.Id);
        Load();
    }

    partial void OnTextChanged(string value)
    {
        if (!_loading)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Keep() => Keep(Field.Id);

    private void Keep(FieldId field)
    {
        if (Text != _stored && _project.Document.Current.Cards.ContainsKey(Card))
        {
            _project.SetValue([Card], field, Value(Text));
            _stored = Text;
        }
    }

    private void Load()
    {
        _loading = true;
        try
        {
            var card = _project.Document.Current.Cards.GetValueOrDefault(Card);
            _stored = card?.Get(Field.Id) is TextValue t ? t.Text : string.Empty;
            Text = _stored;
        }
        finally
        {
            _loading = false;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    // Nothing typed empties the field, as clearing a cell does.
    private static TextValue? Value(string text) => text.Length == 0 ? null : new TextValue(text);

    private static RectD Bounds(Affine placement, double w, double h)
    {
        PointD[] corners = [placement.Apply(new(0, 0)), placement.Apply(new(w, 0)), placement.Apply(new(w, h)), placement.Apply(new(0, h))];
        var (left, top) = (corners.Min(c => c.X), corners.Min(c => c.Y));
        return new RectD(left, top, corners.Max(c => c.X) - left, corners.Max(c => c.Y) - top);
    }
}
