using CommunityToolkit.Mvvm.ComponentModel;
using Hammock.App.Resources;
using Hammock.Model;

namespace Hammock.App.ViewModels;

/// <summary>What a new template starts from: another template, or nothing (<see cref="Id"/> null).</summary>
internal sealed record TemplateStart(TemplateId? Id, string Label);

/// <summary>The New template window: a name, and whether it starts empty or as a copy of one the project has.</summary>
internal sealed partial class NewTemplateViewModel : ObservableObject
{
    private readonly Func<string, string> _freeName;
    private readonly Func<string, string?> _check;
    private string _suggested;

    public NewTemplateViewModel(IEnumerable<TemplateStart> templates, Func<string, string> freeName, Func<string, string?> check)
    {
        _freeName = freeName;
        _check = check;
        Starts = [new TemplateStart(null, Strings.NewTemplate_Empty), .. templates];
        _start = Starts[0];
        _name = _suggested = freeName(Strings.Design_DefaultTemplateName);
    }

    public IReadOnlyList<TemplateStart> Starts { get; }

    public bool CanCopy => Starts.Count > 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Problem), nameof(CanCreate))]
    private string _name;

    [ObservableProperty]
    private TemplateStart _start;

    /// <summary>Why the name can't be used, or null.</summary>
    public string? Problem => _check(Name);

    public bool CanCreate => Problem is null;

    // The suggested name follows what is copied, until another is typed.
    partial void OnStartChanged(TemplateStart value)
    {
        if (Name == _suggested && value is not null)
        {
            Name = _suggested = _freeName(value.Id is null ? Strings.Design_DefaultTemplateName : value.Label);
        }
    }
}
