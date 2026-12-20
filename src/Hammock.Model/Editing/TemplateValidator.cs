using System.Globalization;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Model.Editing;

/// <summary>The rules templates, and the sets' choice of template, must follow (part of <see cref="ProjectValidator"/>).</summary>
internal static class TemplateValidator
{
    public static void Check(Project project, List<string> problems)
    {
        CheckSwatches(project, problems);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, template) in project.Templates)
        {
            if (template.Id != id)
            {
                problems.Add($"Template {template.Id} is stored as {id}.");
            }

            if (!string.IsNullOrWhiteSpace(template.Name) && !names.Add(template.Name.Trim()))
            {
                problems.Add($"Two templates are called \"{template.Name}\".");
            }

            CheckTemplate(project.Schema, template, problems);
            foreach (var missing in template.Colours().OfType<SwatchColour>().Select(s => s.Swatch).Distinct())
            {
                if (project.FindSwatch(missing) is null)
                {
                    problems.Add($"Template \"{template.Name}\" uses swatch {missing}, which doesn't exist.");
                }
            }
        }

        foreach (var set in project.Sets)
        {
            foreach (var template in set.Templates)
            {
                if (!project.Templates.ContainsKey(template))
                {
                    problems.Add($"Set \"{set.Name}\" uses template {template}, which doesn't exist.");
                }
            }

            foreach (var rule in set.TemplateRules)
            {
                CheckCondition(project.Schema, rule.When, $"A template rule of set \"{set.Name}\"", problems);
            }
        }
    }

    private static void CheckSwatches(Project project, List<string> problems)
    {
        var ids = new HashSet<SwatchId>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var swatch in project.Swatches)
        {
            if (!ids.Add(swatch.Id))
            {
                problems.Add($"Swatch ID {swatch.Id} is used twice.");
            }

            if (string.IsNullOrWhiteSpace(swatch.Name) || swatch.Name != swatch.Name.Trim())
            {
                problems.Add($"Swatch {swatch.Id} needs a name without spaces around it.");
            }
            else if (!names.Add(swatch.Name))
            {
                problems.Add($"Two swatches are called \"{swatch.Name}\".");
            }

            if (swatch.Colour is SwatchColour)
            {
                problems.Add($"Swatch \"{swatch.Name}\" is made of another swatch.");
            }
            else if (CheckColour(swatch.Colour) is { } problem)
            {
                problems.Add($"Swatch \"{swatch.Name}\": {problem}");
            }
        }
    }

    private static void CheckTemplate(Schema schema, Template template, List<string> problems)
    {
        var where = $"Template \"{template.Name}\"";
        ProjectValidator.CheckName($"Template {template.Id}", template.Name, problems);
        if (template.Bleed < Length.Zero || template.SafeMargin < Length.Zero)
        {
            problems.Add($"{where} has a negative bleed or safe margin.");
        }

        var ids = new HashSet<LayerId>();
        foreach (var layer in template.AllLayers())
        {
            if (!ids.Add(layer.Id))
            {
                problems.Add($"{where} has layer ID {layer.Id} twice.");
            }

            CheckLayer(schema, layer, $"{where}, layer \"{layer.Name}\"", problems);
        }

        foreach (var rule in template.Rules)
        {
            CheckCondition(schema, rule.When, $"A variant rule of {where}", problems);
            foreach (var change in rule.Changes)
            {
                var layer = template.FindLayer(change.Layer);
                if (layer is null)
                {
                    problems.Add($"A variant rule of {where} changes layer {change.Layer}, which doesn't exist.");
                }
                else if (CheckChange(change, layer) is { } problem)
                {
                    problems.Add($"A variant rule of {where}: {problem}");
                }
            }
        }
    }

    private static string? CheckChange(LayerChange change, Layer layer) => change switch
    {
        SetFill f when layer is not ShapeLayer => $"\"{layer.Name}\" has no fill to change.",
        SetFill f when f.Fill is not null && CheckPaint(f.Fill) is { } p => p,
        SetStrokePaint s when layer is not ShapeLayer => $"\"{layer.Name}\" has no outline to change.",
        SetStrokePaint s when CheckPaint(s.Paint) is { } p => p,
        SetTextColour t when layer is not TextLayer => $"\"{layer.Name}\" isn't a text frame.",
        SetTextColour t when CheckColour(t.Colour) is { } p => p,
        SetOpacity o when !IsFraction(o.Opacity) => "an opacity must be between 0 and 1.",
        _ => null,
    };

    private static void CheckLayer(Schema schema, Layer layer, string where, List<string> problems)
    {
        ProjectValidator.CheckName(where, layer.Name, problems);
        void Problem(string text) => problems.Add($"{where}: {text}");

        if (!IsFraction(layer.Opacity))
        {
            Problem("its opacity must be between 0 and 1.");
        }

        if (!layer.Transform.IsValid)
        {
            Problem("its rotation or scale isn't usable (a scale can't be 0).");
        }

        if (layer is ShapeLayer shape)
        {
            if (shape.Fill is not null && CheckPaint(shape.Fill) is { } fill)
            {
                Problem(fill);
            }

            if (shape.Stroke is not null && CheckStroke(shape.Stroke) is { } stroke)
            {
                Problem(stroke);
            }
        }

        var problem = layer switch
        {
            GroupLayer { Clips: true } g when g.Layers.IsEmpty || g.Layers[0] is not ShapeLayer =>
                "a clipping group's first layer must be a shape, which is the mask.",
            RectangleLayer r when !Positive(r.Width, r.Height) => "its width and height must be above zero.",
            RectangleLayer r when r.CornerRadius < Length.Zero => "its corner radius can't be negative.",
            EllipseLayer e when !Positive(e.Width, e.Height) => "its width and height must be above zero.",
            ImageLayer i when !Positive(i.Width, i.Height) => "its width and height must be above zero.",
            ImageLayer i when !IsAssetPath(i.Asset) => $"\"{i.Asset}\" isn't a path inside the project's assets folder.",
            ImageLayer i when !Enum.IsDefined(i.Fit) => "it has an unknown way to fit its picture.",
            ArtFrameLayer a when !Positive(a.Width, a.Height) => "its width and height must be above zero.",
            ArtFrameLayer a when !(double.IsFinite(a.Scale) && a.Scale > 0) => "its art's scale must be above zero.",
            ArtFrameLayer a when !Enum.IsDefined(a.Fit) => "it has an unknown way to fit its art.",
            TextLayer t when !Positive(t.Width, t.Height) => "its width and height must be above zero.",
            TextLayer t => CheckText(schema, t),
            _ => null,
        };
        if (problem is not null)
        {
            Problem(problem);
        }
    }

    private static string? CheckText(Schema schema, TextLayer text)
    {
        foreach (var part in text.Content)
        {
            if (part is FieldText f && schema.Find(f.Field) is null)
            {
                return $"it shows field {f.Field}, which doesn't exist.";
            }
        }

        var style = text.Style;
        if (string.IsNullOrWhiteSpace(style.FontFamily))
        {
            return "it has no font.";
        }

        if (style.Size <= Length.Zero || !(double.IsFinite(style.Leading) && style.Leading > 0))
        {
            return "its font size and line spacing must be above zero.";
        }

        if (style.Weight is < 1 or > 1000)
        {
            return "its font weight must be between 1 and 1000.";
        }

        if (style.MinimumSize is { } min && (min <= Length.Zero || min > style.Size))
        {
            return "its smallest size must be above zero and no bigger than its size.";
        }

        if (!Enum.IsDefined(style.Alignment) || !Enum.IsDefined(style.VerticalAlignment))
        {
            return "it has an unknown alignment.";
        }

        return CheckColour(style.Colour);
    }

    private static string? CheckStroke(Stroke stroke)
    {
        if (stroke.Width < Length.Zero)
        {
            return "its outline width can't be negative.";
        }

        if (stroke.Dashes.Any(d => d <= Length.Zero))
        {
            return "its dashes and gaps must be longer than zero.";
        }

        if (!Enum.IsDefined(stroke.Join) || !Enum.IsDefined(stroke.Cap))
        {
            return "its outline has an unknown corner or end style.";
        }

        return CheckPaint(stroke.Paint);
    }

    private static string? CheckPaint(Paint paint) => paint switch
    {
        SolidPaint s => CheckColour(s.Colour),
        LinearGradient l => l.Start == l.End ? "a gradient's start and end are the same point." : CheckStops(l.Stops),
        RadialGradient r => r.Radius <= Length.Zero ? "a gradient's radius must be above zero." : CheckStops(r.Stops),
        _ => $"unknown paint {paint.GetType().Name}.",
    };

    private static string? CheckStops(ValueList<GradientStop> stops)
    {
        if (stops.Count < 2)
        {
            return "a gradient needs at least two colours.";
        }

        for (var i = 0; i < stops.Count; i++)
        {
            var stop = stops[i];
            if (!IsFraction(stop.Offset) || !IsFraction(stop.Opacity))
            {
                return "a gradient's positions and opacities must be between 0 and 1.";
            }

            if (i > 0 && stop.Offset < stops[i - 1].Offset)
            {
                return "a gradient's colours must be in order along it.";
            }

            if (CheckColour(stop.Colour) is { } problem)
            {
                return problem;
            }
        }

        return null;
    }

    private static string? CheckColour(Colour colour) => colour switch
    {
        RgbColour rgb => Enum.IsDefined(rgb.Space) ? null : "a colour has an unknown RGB space.",
        CmykColour cmyk => cmyk.IsValid ? null : "CMYK inks must be between 0 and 100 %.",
        SwatchColour => null, // that the swatch exists is checked with the whole project
        _ => $"unknown colour {colour.GetType().Name}.",
    };

    public static void CheckCondition(Schema schema, Condition condition, string where, List<string> problems)
    {
        foreach (var clause in condition.AllOf)
        {
            var field = schema.Find(clause.Field);
            if (field is null)
            {
                problems.Add($"{where} looks at field {clause.Field}, which doesn't exist.");
            }
            else if (CheckClause(field, clause) is { } problem)
            {
                problems.Add($"{where}, on field \"{field.Name}\": {problem}");
            }
        }
    }

    private static string? CheckClause(FieldDef field, Clause clause)
    {
        if (!Allowed(field.Type).Contains(clause.Test))
        {
            return string.Create(CultureInfo.InvariantCulture, $"\"{clause.Test}\" doesn't apply to a {field.Type} field.");
        }

        var count = clause.Values.Count;
        var countOk = clause.Test switch
        {
            Test.IsEmpty or Test.IsNotEmpty => count == 0,
            Test.IsOneOf => count >= 1,
            _ => count == 1,
        };
        if (!countOk)
        {
            return "it compares with the wrong number of values.";
        }

        foreach (var value in clause.Values)
        {
            var fits = (field.Type, value, clause.Test) switch
            {
                (FieldType.Text or FieldType.MultilineText, TextValue t, _) => t.Text.Length > 0,
                (FieldType.Number, NumberValue, _) => true,
                (FieldType.Number, PlaceholderValue p, Test.Is or Test.IsNot or Test.IsOneOf) => !string.IsNullOrWhiteSpace(p.Text),
                (FieldType.Choice or FieldType.MultiChoice, ChoiceValue c, _) => field.Choices.Contains(c.Choice, StringComparer.Ordinal),
                (FieldType.YesNo, YesNoValue, _) => true,
                _ => false,
            };
            if (!fits)
            {
                return $"{Describe(value)} isn't a value this field can have.";
            }
        }

        return null;
    }

    private static Test[] Allowed(FieldType type) => type switch
    {
        FieldType.Text or FieldType.MultilineText => [Test.Is, Test.IsNot, Test.IsOneOf, Test.Contains, Test.IsEmpty, Test.IsNotEmpty],
        FieldType.Number => [Test.Is, Test.IsNot, Test.IsOneOf, Test.IsEmpty, Test.IsNotEmpty, Test.LessThan, Test.LessOrEqual, Test.GreaterThan, Test.GreaterOrEqual],
        FieldType.Choice => [Test.Is, Test.IsNot, Test.IsOneOf, Test.IsEmpty, Test.IsNotEmpty],
        FieldType.MultiChoice => [Test.Contains, Test.IsEmpty, Test.IsNotEmpty],
        FieldType.YesNo => [Test.Is, Test.IsEmpty, Test.IsNotEmpty],
        _ => [],
    };

    private static string Describe(FieldValue value) => value switch
    {
        TextValue t => $"\"{t.Text}\"",
        NumberValue n => n.Number.ToString(CultureInfo.InvariantCulture),
        PlaceholderValue p => $"\"{p.Text}\"",
        ChoiceValue c => $"\"{c.Choice}\"",
        YesNoValue y => y.Value ? "yes" : "no",
        _ => value.GetType().Name,
    };

    private static bool Positive(Length width, Length height) => width > Length.Zero && height > Length.Zero;

    private static bool IsFraction(double value) => value is >= 0 and <= 1;

    // A relative path with forward slashes that stays inside the assets folder: no "..", no drive, no leading slash.
    private static bool IsAssetPath(string path) =>
        !string.IsNullOrWhiteSpace(path)
        && !path.StartsWith('/')
        && path.IndexOfAny(['\\', ':']) < 0
        && path.Split('/').All(part => part.Length > 0 && part != "." && part != "..");
}
