using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Design;

namespace Hammock.App.ViewModels;

/// <summary>A field a property can be bound to, or "not bound" when <see cref="Id"/> is null.</summary>
internal sealed record FieldChoice(FieldId? Id, string Label);

/// <summary>
/// Shown under a property that takes its value from a card field, where that property is set (ADR 0027): "From
/// Element", what the preview card gives it when that needs saying, and a button to stop taking it from the field.
/// </summary>
internal sealed partial class BoundNote(BindingsViewModel owner, BoundProperty property) : ObservableObject
{
    public BoundProperty Property { get; } = property;

    /// <summary>The field's name, or null when the property isn't bound.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBound), nameof(Label))]
    private string? _field;

    public bool IsBound => Field is not null;

    /// <summary>"From Element".</summary>
    public string Label => Field is { } f ? Wording.Format(Strings.Data_From, f) : "";

    /// <summary>What the preview card gives the property, when that needs saying; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    private string _note = "";

    /// <summary>The note is a problem with the card's value, not just information.</summary>
    [ObservableProperty]
    private bool _isProblem;

    public bool HasNote => Note.Length > 0;

    /// <summary>Stops taking the property from the field; the layer's own value shows on every card.</summary>
    [RelayCommand]
    private void Unbind() => owner.Bind(Property, null);
}

/// <summary>
/// The selected layer's properties that come from card fields (ADR 0025, ADR 0027). They are set where the property
/// lives: a colour in the colour picker's Colour by field page, or by dropping a field from the Card data panel onto
/// the layer. This keeps, for one selected layer, a <see cref="BoundNote"/> per bindable property.
/// </summary>
internal sealed partial class BindingsViewModel : ObservableObject
{
    private readonly DesignViewModel _design;

    public BindingsViewModel(DesignViewModel design)
    {
        _design = design;
        Opacity = new BoundNote(this, BoundProperty.Opacity);
        Fill = new BoundNote(this, BoundProperty.Fill);
        Outline = new BoundNote(this, BoundProperty.StrokeColour);
        TextColour = new BoundNote(this, BoundProperty.TextColour);
    }

    private Project Current => _design.Owner.Document.Current;

    private DesignSession? Session => _design.Session;

    private Layer? Layer => Session is { Selection: [var only] } s ? s.Template.FindLayer(only) : null;

    public BoundNote Opacity { get; }

    public BoundNote Fill { get; }

    public BoundNote Outline { get; }

    public BoundNote TextColour { get; }

    private IEnumerable<BoundNote> Notes => [Opacity, Fill, Outline, TextColour];

    /// <summary>Brings the notes up to date with the selection, the template and the preview card.</summary>
    public void Refresh()
    {
        var layer = Layer;
        var card = _design.PreviewCard is { } p && Current.Cards.TryGetValue(p.Id, out var c) ? c : null;
        foreach (var note in Notes)
        {
            var field = layer is null || Session is not { } session ? null : session.Template.BindingOf(layer.Id, note.Property);
            note.Field = field is { } f ? Current.Schema.Find(f)?.Name : null;
            var (text, problem) = field is { } bound && card is not null && layer is not null ? NoteFor(new Binding(layer.Id, note.Property, bound), card) : ("", false);
            note.Note = text;
            note.IsProblem = problem;
        }
    }

    /// <summary>Takes the selected layer's property from a field, or stops when <paramref name="field"/> is null.</summary>
    public void Bind(BoundProperty property, FieldId? field)
    {
        if (Session is { } session && Layer is { } layer && session.Template.BindingOf(layer.Id, property) != field)
        {
            _design.Do(() => _design.Owner.Session.Templates.Bind(session.TemplateId, layer.Id, property, field));
        }
    }

    private (string Note, bool Problem) NoteFor(Binding binding, Card card)
    {
        var (outcome, _) = BoundValues.Read(binding, card, Current.Swatches);
        var value = Wording.Of(card.Get(binding.Field));
        return (binding.Property, outcome) switch
        {
            (BoundProperty.Opacity, BoundOutcome.NotUnderstood) => (Wording.Format(Strings.Data_NotANumber, value), true),
            (_, BoundOutcome.NotUnderstood) => (Wording.Format(Strings.Data_NotAColour, value), true),
            (_, BoundOutcome.Empty) => (Strings.Data_Empty, false),
            _ => ("", false),
        };
    }
}
