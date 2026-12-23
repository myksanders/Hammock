using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Printing;

namespace Hammock.Services.Editing;

/// <summary>
/// The project's print setups (Phase 4, decision U). Hammock's starting setups are offered by every project and are
/// copied to be changed; each change is one undoable edit.
/// </summary>
public sealed class PrintSetupCommands(Document document)
{
    public Document Document { get; } = document ?? throw new ArgumentNullException(nameof(document));

    private Project Current => Document.Current;

    /// <summary>
    /// Adds a copy of <paramref name="from"/> (a starting setup or one of the project's) after the project's own, named
    /// after it ("Home A4 copy", "Home A4 copy 2"), and returns its ID.
    /// </summary>
    public PrintSetupId Copy(PrintSetupId from, string copyWord)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(copyWord);
        var source = Find(from);
        var copy = source.Copy(FreeName($"{source.Name} {copyWord.Trim()}"));
        Document.Edit(EditLabels.CopyPrintSetup, t => t.AddPrintSetup(copy));
        return copy.Id;
    }

    /// <summary>
    /// Replaces one of the project's own setups with <paramref name="setup"/> (a setting changed in Print Setup). False,
    /// changing nothing, when the project refuses it; <see cref="ProjectValidator.PrintSetupProblems"/> says why.
    /// </summary>
    public bool Change(PrintSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        if (setup.IsStarting)
        {
            throw new InvalidOperationException("Hammock's starting setups can't be changed: copy one.");
        }

        if (ProjectValidator.PrintSetupProblems(Current, setup).Any())
        {
            return false;
        }

        Document.Edit(EditLabels.ChangePrintSetup, t => t.UpdatePrintSetup(setup));
        return true;
    }

    /// <summary>Renames one of the project's own setups; false, changing nothing, when the name is blank or taken.</summary>
    public bool Rename(PrintSetupId id, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        name = name.Trim();
        if (name.Length == 0 || Current.AllPrintSetups.Any(s => s.Id != id && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        Document.Edit(EditLabels.RenamePrintSetup, t => t.UpdatePrintSetup(Find(id) with { Name = name }));
        return true;
    }

    public void Delete(PrintSetupId id) => Document.Edit(EditLabels.DeletePrintSetup, t => t.RemovePrintSetup(id));

    public void Move(PrintSetupId id, int index) => Document.Edit(EditLabels.MovePrintSetup, t => t.MovePrintSetup(id, index));

    /// <summary><paramref name="name"/>, or it numbered ("… 2", "… 3") when a setup is already called that.</summary>
    public string FreeName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        name = name.Trim();
        var taken = Current.AllPrintSetups.Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!taken.Contains(name))
        {
            return name;
        }

        for (var n = 2; ; n++)
        {
            if (!taken.Contains($"{name} {n}"))
            {
                return $"{name} {n}";
            }
        }
    }

    private PrintSetup Find(PrintSetupId id) => Current.FindPrintSetup(id) ?? throw new KeyNotFoundException($"Print setup {id} doesn't exist.");
}
