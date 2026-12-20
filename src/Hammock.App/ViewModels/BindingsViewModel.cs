using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Hammock.App.Resources;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Design;

namespace Hammock.App.ViewModels;

/// <summary>A field a property can be bound to, or "not bound" when <see cref="Id"/> is null.</summary>
internal sealed record FieldChoice(FieldId? Id, string Label);

/// <summary>
/// One bindable property of the selected layer in the From card data panel: which field it takes its value from, and
/// what the preview card gives it when that needs saying (an empty field hides the layer; a word that names no colour).
/// </summary>
internal sealed partial class BindingRow : ObservableObject
{
    private readonly BindingsViewModel _owner;
    private bool _refreshing;

    public BindingRow(BindingsViewModel owner, BoundProperty property, IReadOnlyList<FieldChoice> fields)
    {
        _owner = owner;
        Property = property;
        Fields = fields;
        Label = property switch
        {
            BoundProperty.Visible => Strings.Data_Visible,
            BoundProperty.Opacity => Strings.Data_Opacity,
            BoundProperty.Fill => Strings.Data_Fill,
            BoundProperty.StrokeColour => Strings.Data_Outline,
            BoundProperty.TextColour => Strings.Data_TextColour,
            _ => property.ToString(),
        };
        _selected = fields[0];
    }

    public BoundProperty Property { get; }

    public string Label { get; }

    public IReadOnlyList<FieldChoice> Fields { get; }

    [ObservableProperty]
    private FieldChoice _selected;

    /// <summary>What the preview card gives this property, when that needs saying; empty otherwise.</summary>
    [ObservableProperty]
    private string _note = "";

    /// <summary>The note is a problem with the card's value, not just information.</summary>
    [ObservableProperty]
    private bool _isProblem;

    public bool HasNote => Note.Length > 0;

    partial void OnNoteChanged(string value) => OnPropertyChanged(nameof(HasNote));

    partial void OnSelectedChanged(FieldChoice value)
    {
        if (!_refreshing && value is not null)
        {
            _owner.Bind(Property, value.Id);
        }
    }

    public void Show(FieldId? field, string note, bool isProblem)
    {
        _refreshing = true;
        try
        {
            Selected = Fields.FirstOrDefault(f => f.Id == field) ?? Fields[0];
            Note = note;
            IsProblem = isProblem;
        }
        finally
        {
            _refreshing = false;
        }
    }
}

/// <summary>
/// The From card data panel (ADR 0025): binds the selected layer's visibility, opacity and colours to the card's
/// fields. Each property lists only the fields that can give it a value. Text frames take fields in their words.
/// </summary>
internal sealed partial class BindingsViewModel(DesignViewModel design) : ObservableObject
{
    private Project Current => design.Owner.Document.Current;

    private DesignSession? Session => design.Session;

    private Layer? Layer => Session is { Selection: [var only] } s ? s.Template.FindLayer(only) : null;

    public ObservableCollection<BindingRow> Rows { get; } = [];

    [ObservableProperty]
    private bool _hasLayer;

    /// <summary>The project has fields to bind to.</summary>
    [ObservableProperty]
    private bool _hasFields;

    /// <summary>Brings the panel up to date with the selection, the template and the preview card.</summary>
    public void Refresh()
    {
        var layer = Layer;
        HasLayer = layer is not null;
        HasFields = Current.Schema.Fields.Count > 0;
        if (layer is null || Session is not { } session)
        {
            Rows.Clear();
            return;
        }

        var properties = Binding.PropertiesOf(layer);
        var fields = properties.Select(p => FieldsFor(p)).ToList();
        if (Rows.Count != properties.Count || Rows.Zip(properties, fields).Any(x => x.First.Property != x.Second || !x.First.Fields.SequenceEqual(x.Third)))
        {
            Rows.Clear();
            for (var i = 0; i < properties.Count; i++)
            {
                Rows.Add(new BindingRow(this, properties[i], fields[i]));
            }
        }

        var template = session.Template;
        var card = design.PreviewCard is { } p && Current.Cards.TryGetValue(p.Id, out var c) ? c : null;
        foreach (var row in Rows)
        {
            var field = template.BindingOf(layer.Id, row.Property);
            var (note, problem) = field is { } f && card is not null ? NoteFor(new Binding(layer.Id, row.Property, f), card) : ("", false);
            row.Show(field, note, problem);
        }
    }

    public void Bind(BoundProperty property, FieldId? field)
    {
        if (Session is { } session && Layer is { } layer && session.Template.BindingOf(layer.Id, property) != field)
        {
            design.Do(() => design.Owner.Session.Templates.Bind(session.TemplateId, layer.Id, property, field));
        }
    }

    private IReadOnlyList<FieldChoice> FieldsFor(BoundProperty property) =>
    [
        new FieldChoice(null, Strings.Data_NotBound),
        .. Current.Schema.Fields.Where(f => Binding.Accepts(property, f.Type)).Select(f => new FieldChoice(f.Id, f.Name)),
    ];

    private (string Note, bool Problem) NoteFor(Binding binding, Card card)
    {
        var (outcome, _) = BoundValues.Read(binding, card, Current.Swatches);
        var value = Wording.Of(card.Get(binding.Field));
        return (binding.Property, outcome) switch
        {
            (BoundProperty.Visible, BoundOutcome.Empty) => (Strings.Data_HiddenEmpty, false),
            (BoundProperty.Visible, BoundOutcome.Used) when card.Get(binding.Field) is YesNoValue { Value: false } => (Strings.Data_HiddenNo, false),
            (BoundProperty.Opacity, BoundOutcome.NotUnderstood) => (Wording.Format(Strings.Data_NotANumber, value), true),
            (_, BoundOutcome.NotUnderstood) => (Wording.Format(Strings.Data_NotAColour, value), true),
            (BoundProperty.Visible, _) => ("", false),
            (_, BoundOutcome.Empty) => (Strings.Data_Empty, false),
            _ => ("", false),
        };
    }
}
