using System.Collections.Immutable;

namespace Hammock.Persistence.Csv;

/// <summary>How the bytes of a CSV file were read.</summary>
public enum CsvEncoding
{
    Utf8,
    Utf8WithBom,
    Utf16,

    /// <summary>The file wasn't valid UTF-8, so it was read as Latin-1 (older Excel exports). Accents may be wrong.</summary>
    Latin1,
}

/// <summary>
/// The cells of a CSV file, exactly as written: rows may have different lengths, nothing is trimmed and no
/// row is treated as a header yet. Row and column numbers are zero-based.
/// </summary>
public sealed record CsvTable(ImmutableArray<ImmutableArray<string>> Rows, char Delimiter, CsvEncoding Encoding)
{
    public int ColumnCount => Rows.IsEmpty ? 0 : Rows.Max(r => r.Length);

    /// <summary>A cell, or "" where a short row has no such column.</summary>
    public string Cell(int row, int column) => column < Rows[row].Length ? Rows[row][column] : "";
}

/// <summary>A CSV file could not be read; <see cref="Line"/> is the 1-based line where reading stopped.</summary>
public sealed class CsvException : Exception
{
    public CsvException(string message, int line)
        : base(message) => Line = line;

    public CsvException()
    {
    }

    public CsvException(string message)
        : base(message)
    {
    }

    public CsvException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public int Line { get; }
}
