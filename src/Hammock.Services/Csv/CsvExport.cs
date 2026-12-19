using System.Globalization;
using Hammock.Model;
using Hammock.Model.Conversion;
using Hammock.Persistence.Csv;

namespace Hammock.Services.Csv;

/// <summary>
/// Writes cards as CSV, ready to paste back into Google Sheets: a "Hammock ID" column first, so importing the
/// sheet again updates the same cards instead of adding new ones, then one column per field.
/// </summary>
public static class CsvExport
{
    /// <summary>Cards of the given sets (all sets if null), in set order, then creation order.</summary>
    public static byte[] Write(Project project, IReadOnlyCollection<SetId>? sets, CultureInfo culture, YesNoWords words)
    {
        ArgumentNullException.ThrowIfNull(project);
        var fields = project.Schema.Fields;
        List<IReadOnlyList<string>> rows = [];
        rows.Add([ImportOptions.HammockIdHeader, .. fields.Select(f => f.Name)]);
        foreach (var set in project.Sets.Where(s => sets is null || sets.Contains(s.Id)))
        {
            foreach (var card in project.CardsIn(set.Id))
            {
                rows.Add([card.Id.ToString(), .. fields.Select(f => card.Get(f.Id) is { } v ? ValueText.ToText(v, culture, words) : "")]);
            }
        }

        return CsvWriter.Write(rows);
    }
}
