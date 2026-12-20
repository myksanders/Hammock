namespace Hammock.Model.Templates;

/// <summary>Keeps rules in step when a choice field's choices are renamed or merged.</summary>
internal static class RuleChoices
{
    public static Condition Rename(Condition condition, FieldId field, Func<string, string> rename)
    {
        var clauses = condition.AllOf.Select(c => c.Field == field ? Rename(c, rename) : c).ToList();
        return clauses.SequenceEqual(condition.AllOf) ? condition : new Condition([.. clauses]);
    }

    private static Clause Rename(Clause clause, Func<string, string> rename)
    {
        var values = clause.Values
            .Select(v => v is ChoiceValue c ? new ChoiceValue(rename(c.Choice)) : v)
            .Distinct() // merging two choices can make a list name the same one twice
            .ToList();
        return values.SequenceEqual(clause.Values) ? clause : clause with { Values = [.. values] };
    }
}
