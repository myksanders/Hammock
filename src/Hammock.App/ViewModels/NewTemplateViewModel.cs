using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Services.Layouts;

namespace Hammock.App.ViewModels;

/// <summary>What a new template can start from.</summary>
internal enum TemplateStartKind
{
    /// <summary>Nothing.</summary>
    Empty,

    /// <summary>One of the starting layouts, Hammock's or the person's own.</summary>
    Layout,

    /// <summary>A copy of one of the project's templates.</summary>
    Copy,
}

/// <summary>
/// One picture of the New template window: nothing, a starting layout, or another template. A layout carries what each of
/// its fields is matched with, so choosing another and coming back keeps what was changed.
/// </summary>
internal sealed partial class TemplateStart : ObservableObject
{
    private TemplateStart(TemplateStartKind kind, string label, string source, TemplateId? id = null, SavedLayout? layout = null)
    {
        Kind = kind;
        Label = label;
        Source = source;
        Id = id;
        Layout = layout;
    }

    public static TemplateStart Empty() => new(TemplateStartKind.Empty, Strings.NewTemplate_Empty, "");

    public static TemplateStart Copy(TemplateId id, string name) => new(TemplateStartKind.Copy, name, Strings.NewTemplate_FromProject, id: id);

    public static TemplateStart From(SavedLayout layout) =>
        new(TemplateStartKind.Layout, layout.Layout.Name, layout.IsOwn ? Strings.NewTemplate_FromYou : Strings.NewTemplate_FromHammock, layout: layout);

    public TemplateStartKind Kind { get; }

    public bool IsEmpty => Kind == TemplateStartKind.Empty;

    public string Label { get; }

    /// <summary>Whose it is, under the name: "Hammock", "Yours", "In this project".</summary>
    public string Source { get; }

    /// <summary>The template to copy, for a copy.</summary>
    public TemplateId? Id { get; }

    public SavedLayout? Layout { get; }

    /// <summary>Whether it is one of the person's own layouts, which they can share and remove.</summary>
    public bool IsOwn => Layout?.IsOwn == true;

    /// <summary>What it looks like, once drawn.</summary>
    [ObservableProperty]
    private Bitmap? _picture;

    /// <summary>The layout's fields and what each is matched with.</summary>
    public IReadOnlyList<MatchRow> Rows { get; private set; } = [];

    /// <summary>Matches a layout's fields with a project's, by <paramref name="suggest"/>; <paramref name="changed"/> is called when one is changed.</summary>
    public void Suggest(Schema schema, Func<StartingLayout, IReadOnlyList<FieldMatch>> suggest, Action changed)
    {
        if (Layout?.Layout is { } layout)
        {
            Rows = [.. suggest(layout).Select(m => new MatchRow(m, schema.Fields.Where(f => FieldMatching.Accepts(layout, m.Field.Id, f.Type)), changed))];
        }
    }

    public IReadOnlyList<FieldMatch> Matches => [.. Rows.Select(r => r.Match)];
}

/// <summary>One line of a field's list: a field of the project, a new one, or none.</summary>
internal sealed record LayoutFieldChoice(MatchKind Kind, FieldId? To, string Label);

/// <summary>One of the chosen layout's fields, and the project's field that fills it.</summary>
internal sealed partial class MatchRow : ObservableObject
{
    private readonly FieldDef _field;
    private readonly Action _changed;

    public MatchRow(FieldMatch match, IEnumerable<FieldDef> fields, Action changed)
    {
        _field = match.Field;
        _changed = changed;
        Choices =
        [
            .. fields.Select(f => new LayoutFieldChoice(MatchKind.Existing, f.Id, f.Name)),
            new LayoutFieldChoice(MatchKind.NewField, null, Wording.Format(Strings.NewTemplate_AddField, match.Field.Name)),
            new LayoutFieldChoice(MatchKind.LeftOut, null, Strings.NewTemplate_LeaveOut),
        ];
        _choice = Choices.First(c => c.Kind == match.Kind && c.To == match.To);
    }

    public string Name => _field.Name;

    public IReadOnlyList<LayoutFieldChoice> Choices { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLeftOut))]
    private LayoutFieldChoice _choice;

    public bool IsLeftOut => Match.Kind == MatchKind.LeftOut;

    public FieldMatch Match => Choice is { } c ? new FieldMatch(_field, c.Kind, c.To) : new FieldMatch(_field, MatchKind.LeftOut);

    partial void OnChoiceChanged(LayoutFieldChoice value)
    {
        if (value is not null)
        {
            _changed();
        }
    }
}

/// <summary>
/// The New template window: a gallery of what to start from (an empty card, the starting layouts, a copy of one of the
/// project's templates), the new template's name, and, for a layout, which of the project's fields fill it.
/// </summary>
internal sealed partial class NewTemplateViewModel : ObservableObject, IAsyncDisposable
{
    /// <summary>How wide each picture is drawn, in pixels: twice its width in the window.</summary>
    private const int PictureWidth = 352;

    private readonly ProjectViewModel _project;
    private readonly CardSet _set;
    private readonly IDialogs _dialogs;
    private readonly Func<string, string> _freeName;
    private readonly Func<string, string?> _check;
    private readonly TemplatePreviews _previews;
    private string _suggested;

    /// <param name="project">The open project.</param>
    /// <param name="dialogs">For sharing, bringing in and removing layouts.</param>
    /// <param name="set">The set the template is for.</param>
    /// <param name="card">The card to preview with; null when the set has none.</param>
    /// <param name="templates">The project's templates, to copy.</param>
    /// <param name="check">Why a name can't be used, or null.</param>
    public NewTemplateViewModel(
        ProjectViewModel project, IDialogs dialogs, CardSet set, Card? card, IEnumerable<(TemplateId Id, string Name)> templates, Func<string, string?> check)
    {
        _project = project;
        _dialogs = dialogs;
        _set = set;
        _check = check;
        _freeName = project.Session.Templates.FreeName;
        _previews = new TemplatePreviews(
            new PreviewSource(() => project.Document.Current, set.Id, () => card, project.Session.Assets.PathOf, c => project.LocateArt(c).Path) { FontFiles = [.. project.Session.Fonts.Files()] },
            PictureWidth);
        HasCards = card is not null;
        Starts =
        [
            TemplateStart.Empty(),
            .. project.Layouts.Shipped.Concat(project.Layouts.Own()).Select(Offer),
            .. templates.Select(t => TemplateStart.Copy(t.Id, t.Name)),
        ];
        _start = Starts[0];
        _name = _suggested = _freeName(Strings.Design_DefaultTemplateName);
        _previews.Draw(Starts);
    }

    /// <summary>What there is to start from, in the order shown: an empty card first, the project's own templates last.</summary>
    public ObservableCollection<TemplateStart> Starts { get; }

    /// <summary>Whether the set has cards, so the pictures show one of them.</summary>
    public bool HasCards { get; }

    /// <summary>Every picture asked for has been drawn; for tests waiting on the window.</summary>
    public Task Previews => _previews.Finished;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Problem), nameof(CanCreate))]
    private string _name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Rows), nameof(HasRows), nameof(IsOwn), nameof(SizeNote), nameof(CanCreate))]
    private TemplateStart? _start;

    /// <summary>The chosen layout's fields; none for an empty card or a copy.</summary>
    public IReadOnlyList<MatchRow> Rows => Start?.Rows ?? [];

    public bool HasRows => Rows.Count > 0;

    /// <summary>One of the person's own layouts is chosen.</summary>
    public bool IsOwn => Start?.IsOwn == true;

    /// <summary>Says that the layout was made for cards of another size, and what happens to it; null when it wasn't.</summary>
    public string? SizeNote => Start?.Layout?.Layout is { } layout && LayoutFit.IsScaled(layout, _set)
        ? Wording.Format(Strings.NewTemplate_Scaled, ProjectViewModel.SizeText(layout.Front.Size), ProjectViewModel.SizeText(_set.CardSize))
        : null;

    /// <summary>Why the name can't be used, or null.</summary>
    public string? Problem => _check(Name);

    public bool CanCreate => Problem is null && Start is not null;

    // The suggested name follows what is chosen, until another is typed.
    partial void OnStartChanged(TemplateStart? value)
    {
        if (Name == _suggested && value is not null)
        {
            Name = _suggested = _freeName(value.IsEmpty ? Strings.Design_DefaultTemplateName : value.Label);
        }
    }

    private TemplateStart Offer(SavedLayout saved)
    {
        var start = TemplateStart.From(saved);
        var schema = _project.Document.Current.Schema;
        start.Suggest(schema, layout => FieldMatching.Suggest(layout, schema), () => _previews.Draw([start]));
        return start;
    }

    // --- The person's own layouts ---

    /// <summary>Brings in a layout file someone shared, keeps it with the person's own, and chooses it.</summary>
    [RelayCommand]
    private async Task ImportLayoutAsync()
    {
        if (await _dialogs.PickLayoutToOpenAsync(Strings.Layouts_ImportTitle) is not { } file)
        {
            return;
        }

        StartingLayout layout;
        try
        {
            layout = LayoutLibrary.Load(file);
        }
        catch (LayoutUnreadableException e)
        {
            Say(Wording.Format(e.IsNewer ? Strings.Layouts_Newer : Strings.Layouts_CantRead, Path.GetFileName(file)));
            return;
        }

        if (await SaveAsync(_project, _dialogs, layout, Strings.Layouts_ImportTitle, Say) is not { } saved)
        {
            return;
        }

        // In place of the one it replaced, or after the other layouts.
        var start = Offer(saved);
        var old = Starts.FirstOrDefault(s => s.IsOwn && string.Equals(s.Label, start.Label, StringComparison.OrdinalIgnoreCase));
        var at = old is null ? Starts.TakeWhile(s => s.Kind != TemplateStartKind.Copy).Count() : Starts.IndexOf(old);
        if (old is not null)
        {
            Starts.RemoveAt(at);
        }

        Starts.Insert(at, start);
        Start = start;
        _previews.Draw([start]);
    }

    /// <summary>Writes the chosen layout, one of the person's own, to a file to share.</summary>
    [RelayCommand]
    private async Task ExportLayoutAsync()
    {
        if (Start is not { IsOwn: true, Layout: { } saved }
            || await _dialogs.PickLayoutToSaveAsync(Strings.Layouts_ExportTitle, LayoutLibrary.FileName(saved.Layout.Name)) is not { } file)
        {
            return;
        }

        try
        {
            LayoutLibrary.Export(saved.Layout, file);
            Say(null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Say(Wording.Format(Strings.Layouts_CantWrite, e.Message));
        }
    }

    /// <summary>Takes the chosen layout out of the person's own.</summary>
    [RelayCommand]
    private async Task RemoveLayoutAsync()
    {
        if (Start is not { IsOwn: true, Layout: { } saved } start)
        {
            return;
        }

        var answer = await _dialogs.ChooseAsync(Strings.Layouts_RemoveTitle, Wording.Format(Strings.Layouts_RemoveQuestion, saved.Layout.Name),
            [new DialogOption(Strings.Layouts_Remove, IsDestructive: true), new DialogOption(Strings.Button_Cancel, IsDefault: true)]);
        if (answer != 0)
        {
            return;
        }

        try
        {
            _project.Layouts.Remove(saved);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Say(Wording.Format(Strings.Layouts_CantWrite, e.Message));
            return;
        }

        Start = Starts[0];
        Starts.Remove(start);
    }

    /// <summary>
    /// Keeps a layout with the person's own, asking first when one of its name is there. Null when they said no, or it
    /// couldn't be written, which <paramref name="say"/> tells them.
    /// </summary>
    public static async Task<SavedLayout?> SaveAsync(ProjectViewModel project, IDialogs dialogs, StartingLayout layout, string title, Action<string> say)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(say);
        if (project.Layouts.Find(layout.Name) is not null
            && await dialogs.ChooseAsync(title, Wording.Format(Strings.Layouts_ReplaceQuestion, layout.Name),
                [new DialogOption(Strings.Layouts_Replace, IsDestructive: true), new DialogOption(Strings.Button_Cancel, IsDefault: true)]) != 0)
        {
            return null;
        }

        try
        {
            return project.Layouts.Save(layout);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            say(Wording.Format(Strings.Layouts_CantWrite, e.Message));
            return null;
        }
    }

    /// <summary>What went wrong with a layout file, shown in the window; null when nothing did.</summary>
    [ObservableProperty]
    private string? _message;

    private void Say(string? message) => Message = message;

    public ValueTask DisposeAsync() => _previews.DisposeAsync();
}
