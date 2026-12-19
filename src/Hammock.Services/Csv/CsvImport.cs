using System.Collections.Immutable;
using Hammock.Model;
using Hammock.Model.Conversion;

namespace Hammock.Services.Csv;

/// <summary>What a CSV column becomes.</summary>
public enum ColumnTarget
{
    /// <summary>Not imported.</summary>
    Ignore,

    /// <summary>Imported into an existing field.</summary>
    Field,

    /// <summary>Imported into a new field, created by the import.</summary>
    NewField,

    /// <summary>The "Hammock ID" column of an earlier export: identifies cards.</summary>
    HammockId,
}

/// <summary>One column's mapping. <see cref="Field"/> is set for <see cref="ColumnTarget.Field"/>; the name and type for new fields.</summary>
public sealed record ColumnMapping(int Column, ColumnTarget Target, FieldId? Field = null, string? NewFieldName = null, FieldType NewFieldType = FieldType.Text);

/// <summary>Everything the person decides in the import preview.</summary>
public sealed record ImportOptions
{
    /// <summary>The row holding the column names; rows above it are ignored.</summary>
    public int HeaderRow { get; init; }

    /// <summary>Rows the person chose to leave out (test rows, notes), by row number in the file.</summary>
    public ImmutableHashSet<int> SkippedRows { get; init; } = [];

    /// <summary>Leave out rows with nothing in them.</summary>
    public bool SkipBlankRows { get; init; } = true;

    /// <summary>Remove spaces around each cell's text.</summary>
    public bool Trim { get; init; } = true;

    public ImmutableArray<ColumnMapping> Columns { get; init; } = [];

    /// <summary>The column whose text finds existing cards when a row has no Hammock ID (decision B: the card name).</summary>
    public int? MatchColumn { get; init; }

    /// <summary>The set new cards go into, and whose cards are matched by name.</summary>
    public SetId TargetSet { get; init; }

    /// <summary>Delete cards of the target set that the file doesn't contain. Off by default.</summary>
    public bool RemoveMissing { get; init; }

    /// <summary>Choice spellings to merge, per column.</summary>
    public ImmutableDictionary<int, ImmutableList<ChoiceMerge>> Merges { get; init; } = ImmutableDictionary<int, ImmutableList<ChoiceMerge>>.Empty;

    /// <summary>The exact header of the column that identifies cards on re-import. Not translated: it must match in every language.</summary>
    public const string HammockIdHeader = "Hammock ID";
}

/// <summary>What happens to one row of the file.</summary>
public enum RowAction
{
    /// <summary>Becomes a new card.</summary>
    New,

    /// <summary>Updates an existing card.</summary>
    Changed,

    /// <summary>Matches an existing card that already holds exactly these values.</summary>
    Unchanged,

    /// <summary>Left out: chosen by the person, blank, or a problem (see <see cref="RowProblem"/>).</summary>
    Skipped,
}

/// <summary>Why a row was left out.</summary>
public enum RowProblem
{
    None,
    SkippedByChoice,
    Blank,

    /// <summary>The Hammock ID cell isn't an ID.</summary>
    UnreadableId,

    /// <summary>An earlier row already matched the same card.</summary>
    DuplicateInFile,

    /// <summary>Several cards in the set have this name, so it's unclear which to update.</summary>
    AmbiguousMatch,
}

/// <summary>A cell whose text couldn't be kept exactly: <see cref="Lost"/> if it is dropped, otherwise kept in another form.</summary>
public sealed record CellNote(int Row, int Column, bool Lost);

public sealed record RowResult(int Row, RowAction Action, CardId? Card, RowProblem Problem = RowProblem.None);

/// <summary>A blocking problem with the options themselves; the import can't be applied until it's fixed.</summary>
public enum OptionProblem
{
    HeaderRowOutOfRange,
    TwoColumnsForOneField,
    TwoIdColumns,
    UnknownField,
    NewFieldNameEmpty,
    NewFieldNameTaken,
    UnknownSet,
}
