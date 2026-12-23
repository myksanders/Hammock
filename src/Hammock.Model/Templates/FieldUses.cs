namespace Hammock.Model.Templates;

/// <summary>Where templates use a field: what <see cref="FieldUses"/> reports.</summary>
public enum FieldUseKind
{
    /// <summary>A text frame shows the field.</summary>
    Text,

    /// <summary>A layer's property is bound to the field.</summary>
    Binding,

    /// <summary>A variant rule of a template looks at the field.</summary>
    VariantRule,

    /// <summary>A layer shows only on cards whose field passes a test ("Show only when").</summary>
    ShowCondition,

    /// <summary>A set's template rule looks at the field.</summary>
    TemplateRule,

    /// <summary>A node of a layer's look reads the field (Phase 5).</summary>
    Look,
}

/// <summary>
/// One use of a field by a template or a set. <see cref="Owner"/> is the template's or set's name, <see cref="Layer"/>
/// the layer's name (text and bindings), <see cref="Rule"/> the rule's number from 1 (rules). <see cref="Removed"/> is
/// false for a rule that only stops comparing with some of its values ("is one of" with others left).
/// </summary>
public sealed record FieldUse(FieldUseKind Kind, string Owner, string? Layer = null, int? Rule = null, BoundProperty? Property = null, bool Removed = true);

/// <summary>
/// Keeps templates and sets in step with a changed schema (ADR 0025). Deleting a field or a choice, or changing a
/// field's type, can leave text, bindings and rules using what no longer exists. <see cref="Broken"/> lists those uses
/// so the person can see them before agreeing; <see cref="Repair"/> takes them out: the field's words from text,
/// the binding, the whole rule, since a rule without one of its conditions would match cards it never meant to, or a
/// layer's show condition, so the layer shows on every card again.
/// A rule comparing with several values ("is one of") only loses the values that no longer exist, if any are left.
/// </summary>
public static class FieldUses
{
    /// <summary>The uses in <paramref name="project"/> that don't fit <paramref name="schema"/>, in the order of templates then sets.</summary>
    public static IReadOnlyList<FieldUse> Broken(Project project, Schema schema)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(schema);
        var uses = new List<FieldUse>();
        foreach (var template in project.Templates.Values.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            foreach (var text in template.AllLayers().OfType<TextLayer>())
            {
                if (text.Parts.Any(p => p is FieldText f && schema.Find(f.Field) is null))
                {
                    uses.Add(new FieldUse(FieldUseKind.Text, template.Name, text.Name));
                }
            }

            foreach (var binding in template.Bindings.Where(b => !Fits(b, schema)))
            {
                uses.Add(new FieldUse(FieldUseKind.Binding, template.Name, template.FindLayer(binding.Layer)?.Name, Property: binding.Property));
            }

            foreach (var condition in template.ShowConditions)
            {
                if (Fit(condition.When, schema) is var fitted && fitted != condition.When)
                {
                    uses.Add(new FieldUse(FieldUseKind.ShowCondition, template.Name, template.FindLayer(condition.Layer)?.Name, Removed: fitted is null));
                }
            }

            foreach (var look in template.Looks.Where(l => !Fits(l.Graph, schema)))
            {
                uses.Add(new FieldUse(FieldUseKind.Look, template.Name, template.FindLayer(look.Layer)?.Name));
            }

            for (var i = 0; i < template.Rules.Count; i++)
            {
                if (Fit(template.Rules[i].When, schema) is var fitted && fitted != template.Rules[i].When)
                {
                    uses.Add(new FieldUse(FieldUseKind.VariantRule, template.Name, Rule: i + 1, Removed: fitted is null));
                }
            }
        }

        foreach (var set in project.Sets)
        {
            for (var i = 0; i < set.TemplateRules.Count; i++)
            {
                if (Fit(set.TemplateRules[i].When, schema) is var fitted && fitted != set.TemplateRules[i].When)
                {
                    uses.Add(new FieldUse(FieldUseKind.TemplateRule, set.Name, Rule: i + 1, Removed: fitted is null));
                }
            }
        }

        return uses;
    }

    /// <summary>The template without the uses that don't fit <paramref name="schema"/>; the same instance when it has none.</summary>
    public static Template Repair(Template template, Schema schema)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(schema);
        var repaired = template;
        foreach (var text in template.AllLayers().OfType<TextLayer>())
        {
            if (text.Parts.Any(p => p is FieldText f && schema.Find(f.Field) is null))
            {
                repaired = repaired.UpdateLayer(text.Id, l => ((TextLayer)l) with
                {
                    Paragraphs = [.. ((TextLayer)l).Paragraphs.Select(paragraph => paragraph with
                    {
                        Content = [.. paragraph.Content.Where(p => p is not FieldText f || schema.Find(f.Field) is not null)],
                    })],
                });
            }
        }

        if (template.Bindings.Any(b => !Fits(b, schema)))
        {
            repaired = repaired with { Bindings = [.. template.Bindings.Where(b => Fits(b, schema))] };
        }

        // A layer whose condition can't stay shows on every card again, rather than on cards it was never meant for.
        var conditions = template.ShowConditions.Select(c => Fit(c.When, schema) is { } when ? c with { When = when } : null).OfType<ShowCondition>().ToList();
        if (!conditions.SequenceEqual(template.ShowConditions))
        {
            repaired = repaired with { ShowConditions = [.. conditions] };
        }

        // A node whose field is gone keeps its place and wires, without a field: it passes its input through until
        // another is chosen (ADR 0044).
        if (template.Looks.Any(l => !Fits(l.Graph, schema)))
        {
            repaired = repaired with
            {
                Looks = [.. template.Looks.Select(l => Fits(l.Graph, schema) ? l : l with { Graph = WithoutMissingFields(l.Graph, schema) })],
            };
        }

        var rules = template.Rules.Select(r => Fit(r.When, schema) is { } when ? r with { When = when } : null).OfType<VariantRule>().ToList();
        return rules.SequenceEqual(template.Rules) ? repaired : repaired with { Rules = [.. rules] };
    }

    private static bool Fits(LookGraph graph, Schema schema) =>
        graph.AllNodes().SelectMany(n => n.Settings).All(s => s.Value is not FieldSetting f || schema.Find(f.Field) is not null);

    private static LookGraph WithoutMissingFields(LookGraph graph, Schema schema) => graph with
    {
        Nodes = [.. graph.Nodes.Select(n => n with
        {
            Settings = [.. n.Settings.Where(s => s.Value is not FieldSetting f || schema.Find(f.Field) is not null)],
            Inner = n.Inner is { } inner ? WithoutMissingFields(inner, schema) : null,
        })],
    };

    /// <summary>The set without the template rules that don't fit <paramref name="schema"/>; the same instance when it has none.</summary>
    public static CardSet Repair(CardSet set, Schema schema)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(schema);
        var rules = set.TemplateRules.Select(r => Fit(r.When, schema) is { } when ? r with { When = when } : null).OfType<TemplateRule>().ToList();
        return rules.SequenceEqual(set.TemplateRules) ? set : set with { TemplateRules = [.. rules] };
    }

    /// <summary>
    /// The print setup without what no longer fits <paramref name="schema"/>: a copies field that is gone or no longer a
    /// number, and a filter naming a field that is gone. The same instance when nothing changes.
    /// </summary>
    public static Printing.PrintSetup Repair(Printing.PrintSetup setup, Schema schema)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(schema);
        var repaired = setup;
        if (setup.Copies is { } copies && schema.Find(copies) is not { Type: FieldType.Number })
        {
            repaired = repaired with { Copies = null };
        }

        if (setup.Only is { } only && Fit(only, schema) is var fitted && !ReferenceEquals(fitted, only))
        {
            repaired = repaired with { Only = fitted };
        }

        return repaired;
    }

    private static bool Fits(Binding binding, Schema schema) =>
        schema.Find(binding.Field) is { } field && Binding.Accepts(binding.Property, field.Type);

    // The condition as it can stay under the schema: unchanged, narrowed ("is one of" losing values that no longer
    // fit), or null when the rule must go.
    private static Condition? Fit(Condition condition, Schema schema)
    {
        var clauses = new List<Clause>();
        foreach (var clause in condition.AllOf)
        {
            if (schema.Find(clause.Field) is not { } field)
            {
                return null;
            }

            if (clause.ProblemWith(field) is null)
            {
                clauses.Add(clause);
                continue;
            }

            if (clause.Test != Test.IsOneOf)
            {
                return null;
            }

            var narrowed = clause with { Values = [.. clause.Values.Where(v => (clause with { Values = [v] }).ProblemWith(field) is null)] };
            if (narrowed.Values.IsEmpty || narrowed.ProblemWith(field) is not null)
            {
                return null;
            }

            clauses.Add(narrowed);
        }

        return clauses.SequenceEqual(condition.AllOf) ? condition : new Condition([.. clauses]);
    }
}
