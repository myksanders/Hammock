using System.Collections.Immutable;
using System.Globalization;
using Hammock.Model;
using Hammock.Model.Conversion;
using Hammock.Model.Editing;
using Hammock.Persistence.Csv;

namespace Hammock.Services.Csv;

/// <summary>
/// The preview of a CSV import: exactly what will happen to every row ("12 changed, 1 new, 0 removed"),
/// worked out before anything changes. Change the options and plan again; apply it in one edit and the whole
/// import is one undo step.
/// </summary>
public sealed class ImportPlan
{
    private readonly ImmutableArray<FieldDef> _newFields;
    private readonly ImmutableArray<FieldDef> _updatedFields;
    private readonly ImmutableArray<Card> _cards;

    private ImportPlan(ImportOptions options, ImmutableArray<(OptionProblem Problem, int? Column)> problems,
        ImmutableArray<FieldDef> newFields, ImmutableArray<FieldDef> updatedFields, ImmutableArray<Card> cards,
        ImmutableArray<RowResult> rows, ImmutableArray<CellNote> notes, ImmutableDictionary<int, ImmutableList<ChoiceMerge>> suggestions,
        ImmutableArray<CardId> missing)
    {
        Options = options;
        Problems = problems;
        _newFields = newFields;
        _updatedFields = updatedFields;
        _cards = cards;
        Rows = rows;
        Notes = notes;
        Suggestions = suggestions;
        Missing = missing;
    }

    public ImportOptions Options { get; }

    /// <summary>Problems with the options that block the import, with the column at fault where there is one.</summary>
    public ImmutableArray<(OptionProblem Problem, int? Column)> Problems { get; }

    public bool CanApply => Problems.IsEmpty;

    /// <summary>One result per row after the header.</summary>
    public ImmutableArray<RowResult> Rows { get; }

    /// <summary>Cells whose text is kept in another form, or dropped.</summary>
    public ImmutableArray<CellNote> Notes { get; }

    /// <summary>Look-alike choice spellings found in each choice column, which the person may merge.</summary>
    public ImmutableDictionary<int, ImmutableList<ChoiceMerge>> Suggestions { get; }

    /// <summary>Cards of the target set that the file doesn't contain; deleted only if <see cref="ImportOptions.RemoveMissing"/>.</summary>
    public ImmutableArray<CardId> Missing { get; }

    public int NewCount => Rows.Count(r => r.Action == RowAction.New);

    public int ChangedCount => Rows.Count(r => r.Action == RowAction.Changed);

    public int UnchangedCount => Rows.Count(r => r.Action == RowAction.Unchanged);

    public int SkippedCount => Rows.Count(r => r.Action == RowAction.Skipped);

    public int RemovedCount => Options.RemoveMissing ? Missing.Length : 0;

    /// <summary>
    /// Rows that will be imported but have nothing in the name column: often not cards at all (a stray note,
    /// a leftover art number), so the preview points them out for the person to skip or keep.
    /// </summary>
    public ImmutableArray<int> NamelessRows { get; private init; } = [];

    /// <summary>The fields the import creates, in column order.</summary>
    public ImmutableArray<FieldDef> NewFields => _newFields;

    /// <summary>
    /// Suggests options for a file: the first row as column names; columns named like a field go into it,
    /// a "Hammock ID" column identifies cards, every other column becomes a new field with a guessed type;
    /// cards are matched by the name column.
    /// </summary>
    /// <param name="unnamedColumn">A name for columns without a header, with {0} for the column number, e.g. "Column {0}".</param>
    public static ImportOptions Suggest(Project project, CsvSheet sheet, SetId targetSet, string unnamedColumn, CultureInfo culture, YesNoWords words)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(sheet);
        var table = sheet.Table;
        var columns = ImmutableArray.CreateBuilder<ColumnMapping>();
        var newNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var c = 0; c < table.ColumnCount; c++)
        {
            var header = table.Rows.IsEmpty ? "" : table.Cell(0, c).Trim();
            var values = Enumerable.Range(1, Math.Max(0, table.Rows.Length - 1)).Select(r => table.Cell(r, c)).ToList();
            if (string.Equals(header, ImportOptions.HammockIdHeader, StringComparison.OrdinalIgnoreCase))
            {
                columns.Add(new ColumnMapping(c, ColumnTarget.HammockId));
            }
            else if (header.Length > 0 && project.Schema.FindByName(header) is { } field && !columns.Any(m => m.Field == field.Id))
            {
                columns.Add(new ColumnMapping(c, ColumnTarget.Field, field.Id));
            }
            else if (header.Length == 0 && values.All(string.IsNullOrWhiteSpace))
            {
                columns.Add(new ColumnMapping(c, ColumnTarget.Ignore));
            }
            else
            {
                var baseName = header.Length > 0 ? header : string.Format(culture, unnamedColumn, c + 1);
                var name = baseName;
                for (var n = 2; !newNames.Add(name) || project.Schema.FindByName(name) is not null; n++)
                {
                    name = $"{baseName} {n}";
                }

                columns.Add(new ColumnMapping(c, ColumnTarget.NewField, NewFieldName: name, NewFieldType: TypeGuess.Guess(values, culture, words)));
            }
        }

        return new ImportOptions { Columns = columns.ToImmutable(), TargetSet = targetSet, MatchColumn = NameColumn(project, columns) };
    }

    // The card name column: one named like a name, otherwise the first single-line text column.
    private static int? NameColumn(Project project, IReadOnlyList<ColumnMapping> columns)
    {
        string? NameOf(ColumnMapping m) => m.Target == ColumnTarget.Field ? project.Schema.Find(m.Field!.Value)?.Name : m.NewFieldName;
        FieldType? TypeOf(ColumnMapping m) => m.Target == ColumnTarget.Field ? project.Schema.Find(m.Field!.Value)?.Type : m.NewFieldType;
        string[] names = ["Name", "Card Name", "CardName", "Card", "Title"];
        var named = columns.FirstOrDefault(m => m.Target is ColumnTarget.Field or ColumnTarget.NewField
            && names.Contains(NameOf(m), StringComparer.OrdinalIgnoreCase));
        return (named ?? columns.FirstOrDefault(m => m.Target is ColumnTarget.Field or ColumnTarget.NewField && TypeOf(m) == FieldType.Text))?.Column;
    }

    public static ImportPlan Create(Project project, CsvSheet sheet, ImportOptions options, CultureInfo culture, YesNoWords words)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(sheet);
        var table = sheet.Table;
        ArgumentNullException.ThrowIfNull(options);
        var problems = CheckOptions(project, table, options);
        if (problems.Any(p => p.Problem is OptionProblem.HeaderRowOutOfRange or OptionProblem.UnknownSet or OptionProblem.UnknownField))
        {
            return new ImportPlan(options, [.. problems], [], [], [], [], [], ImmutableDictionary<int, ImmutableList<ChoiceMerge>>.Empty, []);
        }

        // The field behind each imported column.
        var targets = new List<(int Column, FieldDef Field, bool IsNew)>();
        foreach (var m in options.Columns)
        {
            if (m.Target == ColumnTarget.Field)
            {
                targets.Add((m.Column, project.Schema.Find(m.Field!.Value)!, false));
            }
            else if (m.Target == ColumnTarget.NewField)
            {
                targets.Add((m.Column, new FieldDef(FieldId.New(), (m.NewFieldName ?? "").Trim(), m.NewFieldType, []), true));
            }
        }

        // The rows that take part.
        var rows = new List<RowResult>();
        var included = new List<(int Row, string[] Cells)>();
        for (var r = options.HeaderRow + 1; r < table.Rows.Length; r++)
        {
            var cells = Enumerable.Range(0, table.ColumnCount)
                .Select(c => options.Trim ? table.Cell(r, c).Trim() : table.Cell(r, c)).ToArray();
            if (options.SkippedRows.Contains(r))
            {
                rows.Add(new RowResult(r, RowAction.Skipped, null, RowProblem.SkippedByChoice));
            }
            else if (options.SkipBlankRows && cells.All(string.IsNullOrWhiteSpace))
            {
                rows.Add(new RowResult(r, RowAction.Skipped, null, RowProblem.Blank));
            }
            else
            {
                included.Add((r, cells));
            }
        }

        // Choice columns: the field's choices, then new spellings from the file. Spellings differing only in case
        // must become one choice; other look-alikes are suggestions, merged only if the person accepts.
        var choiceMaps = new Dictionary<int, Dictionary<string, string>>();
        var suggestions = ImmutableDictionary.CreateBuilder<int, ImmutableList<ChoiceMerge>>();
        for (var i = 0; i < targets.Count; i++)
        {
            var (column, field, _) = targets[i];
            if (!field.HasChoices)
            {
                continue;
            }

            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (_, cells) in included)
            {
                if (ValueText.FromText(cells[column], field.Type, culture, words).Value is { } v)
                {
                    foreach (var choice in v is MultiChoiceValue m ? m.Choices : [((ChoiceValue)v).Choice])
                    {
                        counts[choice] = counts.GetValueOrDefault(choice) + 1;
                    }
                }
            }

            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var group in field.Choices.Concat(counts.Keys).Distinct(StringComparer.Ordinal).GroupBy(c => c, StringComparer.OrdinalIgnoreCase))
            {
                var spellings = group.ToList();
                var into = spellings.FirstOrDefault(field.Choices.Contains) ?? spellings.OrderByDescending(counts.GetValueOrDefault).First();
                foreach (var s in spellings)
                {
                    map[s] = into;
                }
            }

            var accepted = options.Merges.GetValueOrDefault(column) ?? [];
            foreach (var merge in accepted)
            {
                foreach (var from in merge.From)
                {
                    foreach (var key in map.Where(kv => kv.Value == from || kv.Key == from).Select(kv => kv.Key).ToList())
                    {
                        map[key] = map.GetValueOrDefault(merge.Into, merge.Into);
                    }
                }
            }

            choiceMaps[column] = map;
            var finalChoices = field.Choices.Concat(counts.Keys.Select(k => map[k])).Distinct(StringComparer.Ordinal).ToImmutableList();
            targets[i] = (column, field with { Choices = finalChoices }, targets[i].IsNew);
            var remaining = finalChoices
                .Select(c => new KeyValuePair<string, int>(c, counts.Where(kv => map[kv.Key] == c).Sum(kv => kv.Value)))
                .ToList();
            var found = ChoiceSuggestions.Find(remaining).Where(s => !field.Choices.Contains(s.Into) || s.From.Any(f => !field.Choices.Contains(f))).ToImmutableList();
            if (!found.IsEmpty)
            {
                suggestions[column] = found;
            }
        }

        // Find each row's card, then work out its values.
        var idColumn = options.Columns.FirstOrDefault(m => m.Target == ColumnTarget.HammockId)?.Column;
        var matchField = options.MatchColumn is { } mc ? targets.FirstOrDefault(t => t.Column == mc && !t.IsNew).Field : null;
        var byName = matchField is null
            ? []
            : project.CardsIn(options.TargetSet)
                .Where(c => c.Get(matchField.Id) is not null)
                .GroupBy(c => ValueText.ToText(c.Get(matchField.Id)!, culture, words).Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<CardId>();
        var cards = ImmutableArray.CreateBuilder<Card>();
        var notes = ImmutableArray.CreateBuilder<CellNote>();
        foreach (var (row, cells) in included)
        {
            Card? existing = null;
            CardId? fileId = null;
            if (idColumn is { } ic && cells[ic].Trim().Length > 0)
            {
                if (!Guid.TryParse(cells[ic].Trim(), out var guid))
                {
                    rows.Add(new RowResult(row, RowAction.Skipped, null, RowProblem.UnreadableId));
                    continue;
                }

                fileId = new CardId(guid);
                existing = project.Cards.GetValueOrDefault(fileId.Value);
            }
            else if (options.MatchColumn is { } match && cells[match].Trim() is { Length: > 0 } key && byName.TryGetValue(key, out var candidates))
            {
                if (candidates.Count > 1)
                {
                    rows.Add(new RowResult(row, RowAction.Skipped, null, RowProblem.AmbiguousMatch));
                    continue;
                }

                existing = candidates[0];
            }

            var id = existing?.Id ?? fileId ?? CardId.New();
            if (!used.Add(id))
            {
                rows.Add(new RowResult(row, RowAction.Skipped, null, RowProblem.DuplicateInFile));
                continue;
            }

            var card = existing ?? new Card(id, options.TargetSet, ImmutableDictionary<FieldId, FieldValue>.Empty);
            foreach (var (column, field, _) in targets)
            {
                var (value, exact) = ValueText.FromText(cells[column], field.Type, culture, words);
                exact |= value is PlaceholderValue; // a placeholder like "(x)" in a number column is expected, not a change
                if (choiceMaps.TryGetValue(column, out var map))
                {
                    value = value switch
                    {
                        ChoiceValue c => new ChoiceValue(map[c.Choice]),
                        MultiChoiceValue m => new MultiChoiceValue([.. m.Choices.Select(x => map[x]).Distinct(StringComparer.Ordinal)]),
                        _ => value,
                    };
                    exact &= Equals(value, ValueText.FromText(cells[column], field.Type, culture, words).Value);
                }

                if (!exact)
                {
                    notes.Add(new CellNote(row, column, Lost: value is null));
                }

                card = card.With(field.Id, value);
            }

            cards.Add(card);
            var action = existing is null ? RowAction.New : existing.Equals(card) ? RowAction.Unchanged : RowAction.Changed;
            rows.Add(new RowResult(row, action, id));
        }

        var missing = project.CardsIn(options.TargetSet).Select(c => c.Id).Where(id => !used.Contains(id)).ToImmutableArray();
        var updated = targets.Where(t => !t.IsNew && !t.Field.Equals(project.Schema.Find(t.Field.Id))).Select(t => t.Field).ToImmutableArray();
        var nameless = options.MatchColumn is { } nameColumn
            ? included.Where(r => string.IsNullOrWhiteSpace(r.Cells[nameColumn]) && rows.Any(x => x.Row == r.Row && x.Action != RowAction.Skipped)).Select(r => r.Row).ToImmutableArray()
            : [];
        return new ImportPlan(options, [.. problems], [.. targets.Where(t => t.IsNew).Select(t => t.Field)], updated,
            cards.ToImmutable(), [.. rows.OrderBy(r => r.Row)], notes.ToImmutable(), suggestions.ToImmutable(), missing)
        {
            NamelessRows = nameless,
        };
    }

    /// <summary>Makes the import: new fields, new choices, new and updated cards, and removals if chosen. Call inside one edit.</summary>
    public void Apply(Transaction transaction)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        if (!CanApply)
        {
            throw new InvalidOperationException("The import options have problems; fix them first.");
        }

        foreach (var field in _newFields)
        {
            transaction.AddField(field);
        }

        foreach (var field in _updatedFields)
        {
            transaction.UpdateField(field);
        }

        foreach (var card in _cards)
        {
            if (transaction.Project.Cards.ContainsKey(card.Id))
            {
                transaction.UpdateCard(card);
            }
            else
            {
                transaction.AddCard(card);
            }
        }

        if (Options.RemoveMissing)
        {
            foreach (var id in Missing)
            {
                transaction.RemoveCard(id);
            }
        }
    }

    private static List<(OptionProblem Problem, int? Column)> CheckOptions(Project project, CsvTable table, ImportOptions options)
    {
        var problems = new List<(OptionProblem, int?)>();
        if (options.HeaderRow < 0 || options.HeaderRow >= table.Rows.Length)
        {
            problems.Add((OptionProblem.HeaderRowOutOfRange, null));
        }

        if (project.FindSet(options.TargetSet) is null)
        {
            problems.Add((OptionProblem.UnknownSet, null));
        }

        if (options.Columns.Count(m => m.Target == ColumnTarget.HammockId) > 1)
        {
            problems.Add((OptionProblem.TwoIdColumns, null));
        }

        var fields = new HashSet<FieldId>();
        var newNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in options.Columns)
        {
            if (m.Column < 0 || m.Column >= table.ColumnCount)
            {
                problems.Add((OptionProblem.HeaderRowOutOfRange, m.Column));
            }
            else if (m.Target == ColumnTarget.Field && (m.Field is not { } f || project.Schema.Find(f) is null))
            {
                problems.Add((OptionProblem.UnknownField, m.Column));
            }
            else if (m.Target == ColumnTarget.Field && !fields.Add(m.Field!.Value))
            {
                problems.Add((OptionProblem.TwoColumnsForOneField, m.Column));
            }
            else if (m.Target == ColumnTarget.NewField && string.IsNullOrWhiteSpace(m.NewFieldName))
            {
                problems.Add((OptionProblem.NewFieldNameEmpty, m.Column));
            }
            else if (m.Target == ColumnTarget.NewField && (project.Schema.FindByName(m.NewFieldName!) is not null || !newNames.Add(m.NewFieldName!.Trim())))
            {
                problems.Add((OptionProblem.NewFieldNameTaken, m.Column));
            }
        }

        return problems;
    }
}
