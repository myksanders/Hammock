using System.Globalization;
using System.Text;
using Hammock.Model;
using Hammock.Model.Conversion;
using Hammock.Model.Editing;
using Hammock.Services.Csv;

namespace Hammock.Services.Tests;

public sealed class CsvImportTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    // An invented game in the shape of a real design sheet: a name, numbers with placeholders, a type, keywords,
    // rules with line breaks, a deck name, a yes/no column, a blank row and a test row.
    private const string Sheet = """
        Card Name, Cost ,Type,Keywords,Rules,DeckName,Foil
        Goblin,1,Unit,"Fast, Guard",Hits first.,Red,no
        Fireball,(x),Spell,,"Deal X damage.
        Then draw.",Red,yes
        Troll,4,Unit,Guard,Regenerates.,Green,no

        Elf,2,unit,Fast,Taps for mana.,Green,no
        Wolf,3,Unit,"Fast,Guard",Pack hunter.,Green,no
        TEST ROW,99,Unit,,,Red,no
        """;

    private readonly Document _doc = new(Project.Create("Game", "Core set"));

    private SetId Core => _doc.Current.Sets[0].Id;

    private static CsvSheet Table(string text = Sheet) => CsvSheet.Read(Encoding.UTF8.GetBytes(text));

    private ImportOptions Suggest(CsvSheet table) =>
        ImportPlan.Suggest(_doc.Current, table, Core, "Column {0}", English, YesNoWords.English);

    private ImportPlan Plan(CsvSheet table, ImportOptions options) =>
        ImportPlan.Create(_doc.Current, table, options, English, YesNoWords.English);

    private void Import(string text = Sheet, Func<ImportOptions, ImportOptions>? adjust = null)
    {
        var table = Table(text);
        var options = Suggest(table);
        var plan = Plan(table, adjust?.Invoke(options) ?? options);
        _doc.Edit("Import", plan.Apply);
    }

    private FieldDef Field(string name) => _doc.Current.Schema.FindByName(name)!;

    private Card Card(string name) => _doc.Current.Cards.Values.Single(c => c.Get(Field("Card Name").Id) is TextValue t && t.Text == name);

    [Fact]
    public void Columns_become_fields_with_sensible_types()
    {
        var options = Suggest(Table());

        Assert.Equal(
            [FieldType.Text, FieldType.Number, FieldType.Choice, FieldType.MultiChoice, FieldType.MultilineText, FieldType.Choice, FieldType.YesNo],
            options.Columns.Select(c => c.NewFieldType));
        Assert.Equal("Cost", options.Columns[1].NewFieldName); // spaces around headers are trimmed
        Assert.Equal(0, options.MatchColumn);
    }

    [Fact]
    public void The_preview_counts_new_rows_and_reports_skipped_ones_before_anything_changes()
    {
        var table = Table();
        var plan = Plan(table, Suggest(table) with { SkippedRows = [7] });

        Assert.Equal(5, plan.NewCount);
        Assert.Equal(2, plan.SkippedCount);
        Assert.Contains(plan.Rows, r => r.Row == 4 && r.Problem == RowProblem.Blank);
        Assert.Contains(plan.Rows, r => r.Row == 7 && r.Problem == RowProblem.SkippedByChoice);
        Assert.Empty(_doc.Current.Cards);
    }

    [Fact]
    public void Importing_is_one_undo_step()
    {
        var before = _doc.Current;

        Import();

        Assert.Equal(6, _doc.Current.Cards.Count);
        Assert.Equal(7, _doc.Current.Schema.Fields.Count);
        Assert.Equal(1, _doc.UndoCount);
        _doc.Undo();
        Assert.Same(before, _doc.Current);
    }

    [Fact]
    public void Values_arrive_typed_with_placeholders_line_breaks_and_lists_intact()
    {
        Import();

        var fireball = Card("Fireball");
        Assert.Equal(new PlaceholderValue("(x)"), fireball.Get(Field("Cost").Id));
        Assert.Equal(new TextValue("Deal X damage.\nThen draw."), fireball.Get(Field("Rules").Id));
        Assert.Equal(new YesNoValue(true), fireball.Get(Field("Foil").Id));
        Assert.Null(fireball.Get(Field("Keywords").Id));
        Assert.Equal(new MultiChoiceValue(["Fast", "Guard"]), Card("Goblin").Get(Field("Keywords").Id));
        Assert.Equal(new NumberValue(4), Card("Troll").Get(Field("Cost").Id));
    }

    [Fact]
    public void Spellings_that_differ_only_in_case_become_one_choice()
    {
        Import();

        Assert.Equal(["Unit", "Spell"], Field("Type").Choices);
        Assert.Equal(new ChoiceValue("Unit"), Card("Elf").Get(Field("Type").Id));
    }

    [Fact]
    public void Cards_keep_the_order_of_the_sheet()
    {
        Import();

        var names = _doc.Current.Cards.Values.Select(c => (c.Get(Field("Card Name").Id) as TextValue)?.Text);
        Assert.Equal(["Goblin", "Fireball", "Troll", "Elf", "Wolf", "TEST ROW"], names);
    }

    [Fact]
    public void Reimporting_the_same_sheet_by_name_changes_nothing_and_adds_nothing()
    {
        Import();
        var table = Table();

        var plan = Plan(table, Suggest(table));

        Assert.Equal(0, plan.NewCount);
        Assert.Equal(0, plan.ChangedCount);
        Assert.Equal(6, plan.UnchangedCount);
        Assert.All(plan.Options.Columns.Where(c => c.Target != ColumnTarget.Ignore), c => Assert.Equal(ColumnTarget.Field, c.Target));
    }

    [Fact]
    public void Reimporting_an_edited_sheet_updates_the_matching_cards()
    {
        Import();
        var edited = Sheet.Replace("Troll,4", "Troll,5", StringComparison.Ordinal) + "\nDragon,7,Unit,,Flies.,Red,yes";
        var table = Table(edited);

        var plan = Plan(table, Suggest(table));
        _doc.Edit("Import", plan.Apply);

        Assert.Equal((1, 1, 5), (plan.ChangedCount, plan.NewCount, plan.UnchangedCount));
        Assert.Equal(new NumberValue(5), Card("Troll").Get(Field("Cost").Id));
        Assert.Equal(7, _doc.Current.Cards.Count);
    }

    [Fact]
    public void An_exported_sheet_comes_back_by_hammock_id_even_after_renaming_cards()
    {
        Import();
        var exported = Encoding.UTF8.GetString(CsvExport.Write(_doc.Current, null, English, YesNoWords.English));
        var renamed = exported.Replace("Goblin", "Hobgoblin", StringComparison.Ordinal);
        var table = Table(renamed);

        var options = Suggest(table);
        var plan = Plan(table, options);

        Assert.Equal(ColumnTarget.HammockId, options.Columns[0].Target);
        Assert.Equal((0, 1), (plan.NewCount, plan.ChangedCount));
        _doc.Edit("Import", plan.Apply);
        Assert.Equal(6, _doc.Current.Cards.Count);
        Assert.NotNull(Card("Hobgoblin"));
    }

    [Fact]
    public void Export_then_import_round_trips_every_value()
    {
        Import();
        var before = _doc.Current;
        var table = CsvSheet.Read(CsvExport.Write(before, null, English, YesNoWords.English));

        var plan = Plan(table, Suggest(table));

        Assert.Equal(6, plan.UnchangedCount);
        Assert.Empty(plan.Notes);
    }

    [Fact]
    public void Cards_missing_from_the_file_are_kept_unless_removal_is_chosen()
    {
        Import();
        var shorter = string.Join('\n', Sheet.Split('\n').Where(l => !l.StartsWith("Wolf", StringComparison.Ordinal)));
        var table = Table(shorter);

        var keep = Plan(table, Suggest(table));
        var remove = Plan(table, Suggest(table) with { RemoveMissing = true });

        Assert.Single(keep.Missing);
        Assert.Equal(0, keep.RemovedCount);
        Assert.Equal(1, remove.RemovedCount);
        _doc.Edit("Import", remove.Apply);
        Assert.Equal(5, _doc.Current.Cards.Count);
    }

    [Fact]
    public void The_same_card_twice_in_the_file_is_reported_not_duplicated()
    {
        var table = Table("Card Name,Cost\nGoblin,1\nGoblin,2\n");
        Import("Card Name,Cost\nGoblin,1\n");

        var plan = Plan(table, Suggest(table));

        Assert.Contains(plan.Rows, r => r.Problem == RowProblem.DuplicateInFile);
        Assert.Equal(1, plan.UnchangedCount);
    }

    [Fact]
    public void Two_cards_with_the_same_name_make_a_match_ambiguous()
    {
        Import("Card Name,Cost\nGoblin,1\nGoblin,2\n");
        var table = Table("Card Name,Cost\nGoblin,3\n");

        var plan = Plan(table, Suggest(table));

        Assert.Equal(RowProblem.AmbiguousMatch, Assert.Single(plan.Rows).Problem);
    }

    [Fact]
    public void Look_alike_choices_are_suggested_and_merged_when_accepted()
    {
        var text = "Card Name,Type\nA,Creature\nB,Creature\nC,Creatrue\nD,Spell\nE,Spell\nF,Spell\n";
        var table = Table(text);
        var options = Suggest(table);
        var plan = Plan(table, options);

        var merge = Assert.Single(plan.Suggestions[1]);
        Assert.Equal("Creature", merge.Into);

        var merged = Plan(table, options with { Merges = plan.Suggestions });
        _doc.Edit("Import", merged.Apply);

        Assert.Equal(["Creature", "Spell"], Field("Type").Choices);
    }

    [Fact]
    public void Problems_with_the_options_block_the_import()
    {
        var table = Table();
        var options = Suggest(table);
        var clash = options with { Columns = options.Columns.SetItem(1, options.Columns[1] with { NewFieldName = "card name" }) };

        var plan = Plan(table, clash);

        Assert.False(plan.CanApply);
        Assert.Contains((OptionProblem.NewFieldNameTaken, (int?)1), plan.Problems);
        Assert.Throws<InvalidOperationException>(() => _doc.Edit("Import", plan.Apply));
    }

    [Fact]
    public void Untitled_columns_get_names_and_empty_ones_are_ignored()
    {
        var options = Suggest(Table("Card Name,,\nGoblin,x,\nOrc,y,\n"));

        Assert.Equal("Column 2", options.Columns[1].NewFieldName);
        Assert.Equal(ColumnTarget.Ignore, options.Columns[2].Target);
    }

    [Fact]
    public void An_unreadable_id_is_reported()
    {
        var table = Table("Hammock ID,Card Name\nnot-an-id,Goblin\n");

        var plan = Plan(table, Suggest(table));

        Assert.Equal(RowProblem.UnreadableId, Assert.Single(plan.Rows).Problem);
    }

    [Fact]
    public void Rows_without_a_card_name_are_pointed_out()
    {
        var table = Table("Card Name,Art\nGoblin,101\n,102\nOrc,103\n");

        var plan = Plan(table, Suggest(table));

        Assert.Equal([2], plan.NamelessRows);
        Assert.Equal(3, plan.NewCount);
        Assert.Empty(Plan(table, Suggest(table) with { SkippedRows = [2] }).NamelessRows);
    }

    [Fact]
    public void A_sheet_that_is_not_valid_csv_says_on_which_line_reading_stopped()
    {
        var e = Assert.Throws<CsvSheetException>(() => CsvSheet.Read("Name,Rules\nWolf,\"Bites\nBear,Hugs\n"u8));

        Assert.Equal(2, e.Line);
    }

    [Fact]
    public void A_sheet_shows_its_cells_as_written_and_short_rows_read_as_empty()
    {
        var sheet = CsvSheet.Read("Name,Cost\n Wolf ,3\nBear\n"u8);

        Assert.Equal((3, 2), (sheet.RowCount, sheet.ColumnCount));
        Assert.Equal(" Wolf ", sheet.Cell(1, 0));
        Assert.Equal("", sheet.Cell(2, 1));
        Assert.Equal(["Bear"], sheet.Row(2));
        Assert.False(sheet.ReadAsLatin1);
    }
}
