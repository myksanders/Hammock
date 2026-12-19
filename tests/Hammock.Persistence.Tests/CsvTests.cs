using System.Text;
using Hammock.Persistence.Csv;

namespace Hammock.Persistence.Tests;

public sealed class CsvTests
{
    private static CsvTable Read(string text) => CsvReader.Read(Encoding.UTF8.GetBytes(text));

    [Fact]
    public void Plain_rows_and_cells()
    {
        var table = Read("Name,Cost\nGoblin,1\nFireball,3\n");

        Assert.Equal(3, table.Rows.Length);
        Assert.Equal(["Fireball", "3"], table.Rows[2]);
        Assert.Equal(',', table.Delimiter);
        Assert.Equal(CsvEncoding.Utf8, table.Encoding);
    }

    [Fact]
    public void Quoted_cells_keep_commas_quotes_and_line_breaks()
    {
        var table = Read("Name,Rules\r\n\"Goblin, the \"\"Grin\"\"\",\"Draw a card.\r\nThen discard.\"\r\nOrc,Hits\r\n");

        Assert.Equal("Goblin, the \"Grin\"", table.Cell(1, 0));
        Assert.Equal("Draw a card.\nThen discard.", table.Cell(1, 1));
        Assert.Equal(["Orc", "Hits"], table.Rows[2]);
    }

    [Fact]
    public void A_byte_order_mark_is_recognised_and_not_part_of_the_first_header()
    {
        var table = CsvReader.Read([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes("Name,Cost\nGoblin,1")]);

        Assert.Equal("Name", table.Cell(0, 0));
        Assert.Equal(CsvEncoding.Utf8WithBom, table.Encoding);
    }

    [Fact]
    public void Utf16_files_are_read()
    {
        var table = CsvReader.Read([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("Name\nÉté")]);

        Assert.Equal("Été", table.Cell(1, 0));
        Assert.Equal(CsvEncoding.Utf16, table.Encoding);
    }

    [Fact]
    public void Files_that_are_not_utf8_are_read_as_latin1()
    {
        var table = CsvReader.Read(Encoding.Latin1.GetBytes("Name\nCafé"));

        Assert.Equal("Café", table.Cell(1, 0));
        Assert.Equal(CsvEncoding.Latin1, table.Encoding);
    }

    [Theory]
    [InlineData("Name;Cost\nGoblin;1,5\n", ';')]
    [InlineData("Name\tCost\nGoblin\t1\n", '\t')]
    [InlineData("\"A;B\",Cost\nx,1\n", ',')]
    public void The_delimiter_is_detected_from_the_header(string text, char expected)
    {
        var table = Read(text);

        Assert.Equal(expected, table.Delimiter);
        Assert.Equal(2, table.Rows[1].Length);
    }

    [Fact]
    public void Blank_rows_short_rows_and_spaces_are_kept_as_written()
    {
        var table = Read(" Name , Cost\n\nGoblin\n,\n");

        Assert.Equal(" Name ", table.Cell(0, 0));
        Assert.Equal([""], table.Rows[1]);
        Assert.Equal("", table.Cell(2, 1));
        Assert.Equal(["", ""], table.Rows[3]);
    }

    [Fact]
    public void A_last_row_without_a_line_break_is_read()
    {
        Assert.Equal(["Goblin", "1"], Read("Name,Cost\nGoblin,1").Rows[1]);
    }

    [Fact]
    public void An_unclosed_quote_names_the_line_it_started_on()
    {
        var error = Assert.Throws<CsvException>(() => Read("Name\nGoblin\n\"Never\nclosed"));

        Assert.Equal(3, error.Line);
    }

    [Fact]
    public void Written_csv_reads_back_identically()
    {
        string[][] rows =
        [
            ["Hammock ID", "Name", "Rules"],
            ["1", "Goblin, \"Grin\"", "Line one\nLine two"],
            ["2", " padded ", ""],
            ["3", "Été 🗡️", "plain"],
        ];

        var table = CsvReader.Read(CsvWriter.Write(rows));

        Assert.Equal(rows.Length, table.Rows.Length);
        for (var r = 0; r < rows.Length; r++)
        {
            Assert.Equal(rows[r], table.Rows[r]);
        }
    }

    [Fact]
    public void Written_csv_starts_with_a_byte_order_mark_and_uses_crlf()
    {
        var bytes = CsvWriter.Write([["a", "b"], ["c", "d"]]);

        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]);
        Assert.Equal("a,b\r\nc,d\r\n", Encoding.UTF8.GetString(bytes[3..]));
    }
}
