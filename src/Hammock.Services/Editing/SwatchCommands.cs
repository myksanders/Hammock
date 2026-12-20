using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;

namespace Hammock.Services.Editing;

/// <summary>The project's swatches: named colours its templates share. Each change is one undoable edit.</summary>
public sealed class SwatchCommands(Document document)
{
    public Document Document { get; } = document ?? throw new ArgumentNullException(nameof(document));

    private Project Current => Document.Current;

    /// <summary>A free swatch name: <paramref name="wanted"/>, or with a number after it.</summary>
    public string FreeName(string wanted)
    {
        var taken = Current.Swatches.Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var trimmed = wanted.Trim();
        if (!taken.Contains(trimmed))
        {
            return trimmed;
        }

        for (var n = 2; ; n++)
        {
            var name = $"{trimmed} {n}";
            if (!taken.Contains(name))
            {
                return name;
            }
        }
    }

    /// <summary>Adds a swatch at the end of the list. A swatch's colour is a plain colour, never another swatch.</summary>
    public SwatchId Add(string name, Colour colour)
    {
        var swatch = Swatch.Create(FreeName(name), Current.Resolve(colour));
        Document.Edit(EditLabels.AddSwatch, t => t.AddSwatch(swatch));
        return swatch.Id;
    }

    public void Rename(SwatchId id, string name) => Change(EditLabels.RenameSwatch, id, s => s with { Name = name.Trim() });

    /// <summary>Changes the swatch's colour, and so every layer that uses it.</summary>
    public void Recolour(SwatchId id, Colour colour) => Change(EditLabels.RecolourSwatch, id, s => s with { Colour = Current.Resolve(colour) });

    /// <summary>Deletes the swatch. Layers that used it keep its colour.</summary>
    public void Delete(SwatchId id) => Document.Edit(EditLabels.DeleteSwatch, t => t.RemoveSwatch(id));

    public void Move(SwatchId id, int index) => Document.Edit(EditLabels.MoveSwatch, t => t.MoveSwatch(id, index));

    private void Change(string label, SwatchId id, Func<Swatch, Swatch> change)
    {
        var swatch = Current.FindSwatch(id) ?? throw new KeyNotFoundException($"Swatch {id} doesn't exist.");
        Document.Edit(label, t => t.UpdateSwatch(change(swatch)));
    }
}
