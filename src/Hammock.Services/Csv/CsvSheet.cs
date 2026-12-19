using Hammock.Persistence.Csv;

namespace Hammock.Services.Csv;

/// <summary>
/// A CSV file read for import: the cells exactly as written (no header row chosen, nothing trimmed). This is
/// the App's way in to CSV import; the file format itself stays in the persistence layer (ADR 0010).
/// Row and column numbers are zero-based.
/// </summary>
public sealed class CsvSheet
{
    private CsvSheet(CsvTable table) => Table = table;

    public int RowCount => Table.Rows.Length;

    public int ColumnCount => Table.ColumnCount;

    /// <summary>True when the file wasn't valid UTF-8 and was read as Latin-1, so accented letters may be wrong.</summary>
    public bool ReadAsLatin1 => Table.Encoding == CsvEncoding.Latin1;

    internal CsvTable Table { get; }

    /// <summary>Reads a CSV file. Throws <see cref="CsvSheetException"/> if it isn't valid CSV, or an I/O exception.</summary>
    public static CsvSheet ReadFile(string path) => Read(File.ReadAllBytes(path));

    /// <summary>Reads CSV bytes. Throws <see cref="CsvSheetException"/> if they aren't valid CSV.</summary>
    public static CsvSheet Read(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return new CsvSheet(CsvReader.Read(bytes));
        }
        catch (CsvException e)
        {
            throw new CsvSheetException(e.Message, e.Line, e);
        }
    }

    /// <summary>A cell, or "" where a short row has no such column.</summary>
    public string Cell(int row, int column) => Table.Cell(row, column);

    /// <summary>The cells of one row as written; rows may differ in length.</summary>
    public IReadOnlyList<string> Row(int row) => Table.Rows[row];
}

/// <summary>A CSV file could not be read; <see cref="Line"/> is the 1-based line where reading stopped.</summary>
public sealed class CsvSheetException : Exception
{
    public CsvSheetException(string message, int line, Exception? innerException = null)
        : base(message, innerException) => Line = line;

    public CsvSheetException()
    {
    }

    public CsvSheetException(string message)
        : base(message)
    {
    }

    public CsvSheetException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public int Line { get; }
}
