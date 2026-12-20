using System.Collections.Immutable;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Services.Csv;

namespace Hammock.App.ViewModels;

/// <summary>What a column can become, as shown in its drop-down.</summary>
internal sealed record ImportTarget(string Text, ColumnTarget Kind, FieldId? Field = null)
{
    public override string ToString() => Text;
}

internal sealed record SetChoice(SetId Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>
/// The CSV import preview: how each column maps, which rows come in, and, recalculated after every change,
/// exactly what will happen. Nothing changes until the person presses Import.
/// </summary>
internal sealed partial class ImportViewModel : ObservableObject
{
    private readonly CsvSheet _table;
    private readonly Document _document;
    private bool _building = true;

    private ImportViewModel(string file, CsvSheet table, Document document, SetId targetSet)
    {
        FileName = Path.GetFileName(file);
        _table = table;
        _document = document;
        var p = document.Current;
        var options = ImportPlan.Suggest(p, table, targetSet, Strings.Import_UnnamedColumn, Wording.Culture, Wording.YesNo);
        Sets = [.. p.Sets.Select(s => new SetChoice(s.Id, s.Name))];
        _targetSet = Sets.First(s => s.Id == targetSet);
        List<ImportTarget> targets =
        [
            new(Strings.Import_TargetIgnore, ColumnTarget.Ignore),
            new(Strings.Import_TargetNew, ColumnTarget.NewField),
            new(Strings.Import_TargetId, ColumnTarget.HammockId),
            .. p.Schema.Fields.Select(f => new ImportTarget(Wording.Format(Strings.Import_TargetField, f.Name), ColumnTarget.Field, f.Id)),
        ];
        foreach (var m in options.Columns)
        {
            Columns.Add(new ImportColumn(this, m, table.RowCount == 0 ? "" : table.Cell(0, m.Column), Sample(m.Column), targets));
        }

        MatchChoices = [new(-1, Strings.Import_MatchNone), .. Columns.Select(c => new MatchChoice(c.Index, c.Header))];
        _match = MatchChoices.FirstOrDefault(m => m.Column == options.MatchColumn) ?? MatchChoices[0];
        for (var r = 1; r < table.RowCount; r++)
        {
            Rows.Add(new ImportRow(this, r, string.Join("  ·  ", table.Row(r).Where(c => !string.IsNullOrWhiteSpace(c)).Take(4))));
        }

        _building = false;
        Replan();
    }

    public static ImportViewModel Load(string file, Document document, SetId targetSet) =>
        new(file, CsvSheet.ReadFile(file), document, targetSet);

    public string FileName { get; }

    public bool ReadAsLatin1 => _table.ReadAsLatin1;

    public ObservableCollection<ImportColumn> Columns { get; } = [];

    public ObservableCollection<ImportRow> Rows { get; } = [];

    public IReadOnlyList<SetChoice> Sets { get; }

    public IReadOnlyList<MatchChoice> MatchChoices { get; }

    public static IReadOnlyList<FieldType> Types => Wording.AllTypes;

    [ObservableProperty]
    private SetChoice _targetSet;

    [ObservableProperty]
    private MatchChoice _match;

    [ObservableProperty]
    private bool _trim = true;

    [ObservableProperty]
    private bool _skipBlankRows = true;

    [ObservableProperty]
    private bool _removeMissing;

    [ObservableProperty]
    private bool _mergeLookAlikes = true;

    [ObservableProperty]
    private ImportPlan? _plan;

    [ObservableProperty]
    private string _summary = "";

    [ObservableProperty]
    private string _warnings = "";

    [ObservableProperty]
    private bool _canImport;

    partial void OnTargetSetChanged(SetChoice value) => Replan();

    partial void OnMatchChanged(MatchChoice value) => Replan();

    partial void OnTrimChanged(bool value) => Replan();

    partial void OnSkipBlankRowsChanged(bool value) => Replan();

    partial void OnRemoveMissingChanged(bool value) => Replan();

    partial void OnMergeLookAlikesChanged(bool value) => Replan();

    internal void Replan()
    {
        if (_building)
        {
            return;
        }

        var options = new ImportOptions
        {
            Columns = [.. Columns.Select(c => c.ToMapping())],
            MatchColumn = Match.Column >= 0 ? Match.Column : null,
            TargetSet = TargetSet.Id,
            Trim = Trim,
            SkipBlankRows = SkipBlankRows,
            RemoveMissing = RemoveMissing,
            SkippedRows = [.. Rows.Where(r => !r.Include).Select(r => r.Row)],
        };
        var plan = ImportPlan.Create(_document.Current, _table, options, Wording.Culture, Wording.YesNo);
        if (MergeLookAlikes && !plan.Suggestions.IsEmpty)
        {
            plan = ImportPlan.Create(_document.Current, _table, options with { Merges = plan.Suggestions }, Wording.Culture, Wording.YesNo);
        }

        Plan = plan;
        CanImport = plan.CanApply;
        Summary = plan.CanApply
            ? Wording.Format(Strings.Import_Summary, plan.NewCount, plan.ChangedCount, plan.UnchangedCount, plan.SkippedCount, plan.RemovedCount)
            : string.Join("\n", plan.Problems.Select(p => Wording.Format(Strings.Import_Problem, ProblemText(p.Problem), p.Column is { } c ? Columns[c].Header : "")));
        var warnings = new List<string>();
        if (ReadAsLatin1)
        {
            warnings.Add(Strings.Import_WarnLatin1);
        }

        if (plan.NamelessRows.Length > 0)
        {
            warnings.Add(Wording.Format(Strings.Import_WarnNameless, plan.NamelessRows.Length, string.Join(", ", plan.NamelessRows.Select(r => r + 1))));
        }

        if (plan.Notes.Length > 0)
        {
            warnings.Add(Wording.Format(Strings.Import_WarnNotes, plan.Notes.Count(n => !n.Lost), plan.Notes.Count(n => n.Lost)));
        }

        if (!RemoveMissing && plan.Missing.Length > 0)
        {
            warnings.Add(Wording.Format(Strings.Import_WarnMissing, plan.Missing.Length));
        }

        var merged = MergeLookAlikes ? Plan.Options.Merges : plan.Suggestions;
        warnings.AddRange(merged.SelectMany(kv => kv.Value.Select(m => Wording.Format(MergeLookAlikes ? Strings.Import_Merged : Strings.Import_LookAlike,
            Columns[kv.Key].Header, string.Join(", ", m.From.Select(f => $"\"{f}\"")), m.Into))));
        Warnings = string.Join("\n", warnings);
        foreach (var row in Rows)
        {
            row.Status = plan.Rows.FirstOrDefault(r => r.Row == row.Row) is { } result ? RowText(result) : "";
            row.IsNameless = plan.NamelessRows.Contains(row.Row);
        }
    }

    private string Sample(int column) =>
        string.Join(", ", Enumerable.Range(1, Math.Max(0, _table.RowCount - 1)).Select(r => _table.Cell(r, column).Trim()).Where(v => v.Length > 0).Distinct().Take(3));

    private static string RowText(RowResult r) => r.Action switch
    {
        RowAction.New => Strings.Import_RowNew,
        RowAction.Changed => Strings.Import_RowChanged,
        RowAction.Unchanged => Strings.Import_RowUnchanged,
        _ => r.Problem switch
        {
            RowProblem.Blank => Strings.Import_RowBlank,
            RowProblem.UnreadableId => Strings.Import_RowBadId,
            RowProblem.DuplicateInFile => Strings.Import_RowDuplicate,
            RowProblem.AmbiguousMatch => Strings.Import_RowAmbiguous,
            _ => Strings.Import_RowSkipped,
        },
    };

    private static string ProblemText(OptionProblem p) => p switch
    {
        OptionProblem.TwoColumnsForOneField => Strings.Import_ProblemTwoColumns,
        OptionProblem.TwoIdColumns => Strings.Import_ProblemTwoIds,
        OptionProblem.NewFieldNameEmpty => Strings.Name_Empty,
        OptionProblem.NewFieldNameTaken => Strings.Name_Taken,
        _ => Strings.Import_ProblemOther,
    };
}

internal sealed record MatchChoice(int Column, string Header)
{
    public override string ToString() => Header;
}

/// <summary>One column of the file and what it becomes.</summary>
internal sealed partial class ImportColumn : ObservableObject
{
    private readonly ImportViewModel _import;

    public ImportColumn(ImportViewModel import, ColumnMapping mapping, string header, string sample, IReadOnlyList<ImportTarget> targets)
    {
        _import = import;
        Index = mapping.Column;
        Header = header.Trim().Length > 0 ? header.Trim() : Wording.Format(Strings.Import_UnnamedColumn, mapping.Column + 1);
        Sample = sample;
        Targets = targets;
        _target = targets.First(t => t.Kind == mapping.Target && t.Field == mapping.Field);
        _newName = mapping.NewFieldName ?? Header;
        _newType = mapping.NewFieldType;
    }

    public int Index { get; }

    public string Header { get; }

    public string Sample { get; }

    public IReadOnlyList<ImportTarget> Targets { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNew))]
    private ImportTarget _target;

    [ObservableProperty]
    private string _newName;

    [ObservableProperty]
    private FieldType _newType;

    public bool IsNew => Target.Kind == ColumnTarget.NewField;

    partial void OnTargetChanged(ImportTarget value) => _import.Replan();

    partial void OnNewNameChanged(string value) => _import.Replan();

    partial void OnNewTypeChanged(FieldType value) => _import.Replan();

    public ColumnMapping ToMapping() => new(Index, Target.Kind, Target.Field, NewName, NewType);
}

/// <summary>One row of the file: whether it comes in, and what happens to it.</summary>
internal sealed partial class ImportRow(ImportViewModel import, int row, string preview) : ObservableObject
{
    public int Row { get; } = row;

    public string Number => (Row + 1).ToString(Wording.Culture);

    public string Preview { get; } = preview;

    [ObservableProperty]
    private bool _include = true;

    [ObservableProperty]
    private string _status = "";

    [ObservableProperty]
    private bool _isNameless;

    partial void OnIncludeChanged(bool value) => import.Replan();
}
