using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Model.Editing;

/// <summary>The rules templates, and the sets' choice of template, must follow (part of <see cref="ProjectValidator"/>).</summary>
internal static class TemplateValidator
{
    public static void Check(Project project, List<string> problems)
    {
        CheckSwatches(project, problems);
        CheckParagraphStyles(project, problems);
        CheckSymbols(project, problems);
        CheckKeywords(project, problems);
        CheckTextRules(project, problems);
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

    private static void CheckKeywords(Project project, List<string> problems)
    {
        var ids = new HashSet<KeywordId>();
        var words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var keyword in project.Keywords)
        {
            if (!ids.Add(keyword.Id))
            {
                problems.Add($"Keyword ID {keyword.Id} is used twice.");
            }

            foreach (var word in keyword.Words)
            {
                if (!Keyword.IsValidWord(word))
                {
                    problems.Add($"Keyword {keyword.Id}: \"{word}\" needs to be words on one line, without braces or spaces around them.");
                }
                else if (!words.Add(word))
                {
                    problems.Add($"Two keywords are written \"{word}\".");
                }
            }

            if (!Enum.IsDefined(keyword.ShowReminder))
            {
                problems.Add($"Keyword \"{keyword.Name}\": it has an unknown choice of when to show its reminder.");
            }

            CheckCharacterStyle(project, keyword.Style, $"Keyword \"{keyword.Name}\"", problems);
        }

        CheckCharacterStyle(project, project.ReminderStyle, "The reminder style", problems);
    }

    // A pattern that can't be read is allowed: the panel explains it, and it styles nothing until it is fixed.
    private static void CheckTextRules(Project project, List<string> problems)
    {
        var ids = new HashSet<TextRuleId>();
        foreach (var rule in project.TextRules)
        {
            var where = $"Text rule \"{rule.Name}\"";
            if (!ids.Add(rule.Id))
            {
                problems.Add($"Text rule ID {rule.Id} is used twice.");
            }

            if (string.IsNullOrWhiteSpace(rule.Name) || rule.Name != rule.Name.Trim())
            {
                problems.Add($"Text rule {rule.Id} needs a name without spaces around it.");
            }

            if (rule.Pattern is null)
            {
                problems.Add($"{where} has no pattern.");
            }

            foreach (var template in rule.Templates ?? [])
            {
                if (!project.Templates.ContainsKey(template))
                {
                    problems.Add($"{where} applies on template {template}, which doesn't exist.");
                }
            }

            CheckCharacterStyle(project, rule.Style, where, problems);
        }
    }

    private static void CheckCharacterStyle(Project project, CharacterStyle? style, string where, List<string> problems)
    {
        if (style is null)
        {
            problems.Add($"{where} is missing.");
            return;
        }

        if (style.Weight is { } weight && weight is < 1 or > 1000)
        {
            problems.Add($"{where}: its weight must be from 1 to 1000.");
        }

        if (style.FontFamily is { } family && string.IsNullOrWhiteSpace(family))
        {
            problems.Add($"{where}: its font needs a name.");
        }

        if (style.Colour is SwatchColour swatch && project.FindSwatch(swatch.Swatch) is null)
        {
            problems.Add($"{where} uses swatch {swatch.Swatch}, which doesn't exist.");
        }
    }

    private static void CheckSymbols(Project project, List<string> problems)
    {
        var ids = new HashSet<SymbolId>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var symbol in project.Symbols)
        {
            var where = $"Symbol \"{symbol.Name}\"";
            if (!ids.Add(symbol.Id))
            {
                problems.Add($"Symbol ID {symbol.Id} is used twice.");
            }

            if (!Symbol.IsValidName(symbol.Name))
            {
                problems.Add($"Symbol {symbol.Id} needs a name without braces, line breaks or spaces around it.");
            }
            else if (!names.Add(symbol.Name))
            {
                problems.Add($"Two symbols are called \"{symbol.Name}\".");
            }

            if (!Positive(symbol.Width, symbol.Height))
            {
                problems.Add($"{where}: its width and height must be above zero.");
            }

            if (!(double.IsFinite(symbol.Scale) && symbol.Scale > 0))
            {
                problems.Add($"{where}: its size in text must be above zero.");
            }

            if (!Enum.IsDefined(symbol.Placement))
            {
                problems.Add($"{where}: it has an unknown way to sit on the line.");
            }

            switch (symbol.Art)
            {
                case PictureArt picture when !IsAssetPath(picture.Asset):
                    problems.Add($"{where}: \"{picture.Asset}\" isn't a path inside the project's assets folder.");
                    break;
                case DrawnArt drawn:
                    CheckDrawing(project.Schema, drawn, where, problems);
                    break;
                case null:
                    problems.Add($"{where}: it shows nothing.");
                    break;
            }
        }
    }

    // A symbol's drawing: shapes, groups and pictures in plain colours, each layer usable as in a template.
    private static void CheckDrawing(Schema schema, DrawnArt drawn, string where, List<string> problems)
    {
        var drawing = Template.Create("Symbol", new PhysicalSize(Length.Point(1), Length.Point(1))) with { Layers = drawn.Layers };
        var ids = new HashSet<LayerId>();
        foreach (var layer in drawing.AllLayers())
        {
            if (!ids.Add(layer.Id))
            {
                problems.Add($"{where} has layer ID {layer.Id} twice.");
            }

            if (layer is TextLayer or ArtFrameLayer)
            {
                problems.Add($"{where}, layer \"{layer.Name}\": a symbol can't hold text or card art.");
            }

            CheckLayer(schema, layer, $"{where}, layer \"{layer.Name}\"", problems);
        }

        if (drawing.Colours().OfType<SwatchColour>().Any())
        {
            problems.Add($"{where}: a symbol's colours are plain colours, not swatches.");
        }
    }

    private static void CheckParagraphStyles(Project project, List<string> problems)
    {
        var ids = new HashSet<ParagraphStyleId>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var style in project.ParagraphStyles)
        {
            if (!ids.Add(style.Id))
            {
                problems.Add($"Paragraph style ID {style.Id} is used twice.");
            }

            if (string.IsNullOrWhiteSpace(style.Name) || style.Name != style.Name.Trim())
            {
                problems.Add($"Paragraph style {style.Id} needs a name without spaces around it.");
            }
            else if (!names.Add(style.Name))
            {
                problems.Add($"Two paragraph styles are called \"{style.Name}\".");
            }

            if (CheckTextStyle(style.Style) is { } problem)
            {
                problems.Add($"Paragraph style \"{style.Name}\": {problem}");
            }

            foreach (var colour in new[] { style.Style.Colour, style.Style.Divider?.Colour }.OfType<SwatchColour>())
            {
                if (project.FindSwatch(colour.Swatch) is null)
                {
                    problems.Add($"Paragraph style \"{style.Name}\" uses swatch {colour.Swatch}, which doesn't exist.");
                }
            }
        }

        foreach (var template in project.Templates.Values)
        {
            CheckBack(project, template, problems);
            foreach (var missing in template.Paragraphs().Select(p => p.Linked).OfType<ParagraphStyleId>().Distinct())
            {
                if (project.FindParagraphStyle(missing) is null)
                {
                    problems.Add($"Template \"{template.Name}\" uses paragraph style {missing}, which doesn't exist.");
                }
            }
        }
    }

    // A back (decision X) is another template of the front's size, which has no back of its own. Either may be turned on its
    // side (ADR 0054): it's the same card.
    private static void CheckBack(Project project, Template front, List<string> problems)
    {
        if (front.Back is not { } id)
        {
            return;
        }

        if (id == front.Id)
        {
            problems.Add($"Template \"{front.Name}\" is its own back.");
        }
        else if (project.FindTemplate(id) is not { } back)
        {
            problems.Add($"Template \"{front.Name}\" has back {id}, which doesn't exist.");
        }
        else if (back.Back is not null)
        {
            problems.Add($"Template \"{front.Name}\"'s back, \"{back.Name}\", has a back of its own.");
        }
        else if (back.Size != front.Size && back.Size != new PhysicalSize(front.Size.Height, front.Size.Width))
        {
            problems.Add($"Template \"{front.Name}\" is {front.Size}, but its back \"{back.Name}\" is {back.Size}.");
        }
        else if (project.Sets.Any(s => s.Template == id || s.TemplateRules.Any(r => r.Template == id)))
        {
            problems.Add($"Template \"{back.Name}\" is a back, so a set can't draw its cards' fronts with it.");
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

        var bound = new HashSet<(LayerId, BoundProperty)>();
        foreach (var binding in template.Bindings)
        {
            if (!bound.Add((binding.Layer, binding.Property)))
            {
                problems.Add($"{where} binds the same property of layer {binding.Layer} twice.");
            }

            if (CheckBinding(schema, template, binding) is { } problem)
            {
                problems.Add($"A binding of {where}: {problem}");
            }
        }

        var shown = new HashSet<LayerId>();
        foreach (var condition in template.ShowConditions)
        {
            if (!shown.Add(condition.Layer))
            {
                problems.Add($"{where} gives layer {condition.Layer} two show conditions.");
            }

            if (template.FindLayer(condition.Layer) is null)
            {
                problems.Add($"{where} shows layer {condition.Layer} on a condition, but it doesn't exist.");
            }

            CheckCondition(schema, condition.When, $"A show condition of {where}", problems);
        }

        var looked = new HashSet<LayerId>();
        foreach (var look in template.Looks)
        {
            if (!looked.Add(look.Layer))
            {
                problems.Add($"{where} gives layer {look.Layer} two looks.");
            }

            if (template.FindLayer(look.Layer) is null)
            {
                problems.Add($"{where} has a look for layer {look.Layer}, but it doesn't exist.");
            }

            CheckGraph(look.Graph, $"The look of layer {look.Layer} in {where}", inGroup: false, problems);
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

    private static string? CheckBinding(Schema schema, Template template, Binding binding)
    {
        var layer = template.FindLayer(binding.Layer);
        var field = schema.Find(binding.Field);
        return (layer, field) switch
        {
            (null, _) => $"layer {binding.Layer} doesn't exist.",
            (_, null) => $"field {binding.Field} doesn't exist.",
            _ when !Enum.IsDefined(binding.Property) => "it binds an unknown property.",
            _ when !Binding.PropertiesOf(layer).Contains(binding.Property) => $"\"{layer.Name}\" has no {binding.Property} to bind.",
            _ when !Binding.Accepts(binding.Property, field.Type) => $"a {field.Type} field can't give {binding.Property} a value.",
            _ => null,
        };
    }

    private static string? CheckChange(LayerChange change, Layer layer) => change switch
    {
        SetFill f when layer is not ShapeLayer => $"\"{layer.Name}\" has no fill to change.",
        SetFill f when f.Fill is not null && CheckPaint(f.Fill) is { } p => p,
        SetStrokePaint when !LayerOutline.IsPossibleOn(layer) => $"\"{layer.Name}\" has no outline to change.",
        SetStrokePaint s when CheckPaint(s.Paint) is { } p => p,
        SetTextColour t when layer is not TextLayer => $"\"{layer.Name}\" isn't a text frame.",
        SetTextColour t when CheckColour(t.Colour) is { } p => p,
        SetFinish f when !IsFinish(f.Finish) => "it gives an unknown finish.",
        SetOpacity o when !IsFraction(o.Opacity) => "an opacity must be between 0 and 1.",
        _ => null,
    };

    private static bool IsFinish(LayerFinish finish) => (finish & ~(LayerFinish.Foil | LayerFinish.Gloss | LayerFinish.Raised)) == 0;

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

        }

        if (LayerOutline.Of(layer) is { } outline && CheckStroke(outline) is { } stroke)
        {
            Problem(stroke);
        }

        if (!Enum.IsDefined(layer.Blend))
        {
            Problem("it has an unknown blend mode.");
        }

        if (!IsFinish(layer.Finish))
        {
            Problem("it has an unknown finish.");
        }

        if (layer is ImageLayer { Scaling: var ofPicture } && !Enum.IsDefined(ofPicture) || layer is ArtFrameLayer { Scaling: var ofArt } && !Enum.IsDefined(ofArt))
        {
            Problem("it has an unknown way to scale its picture.");
        }

        var problem = layer switch
        {
            GroupLayer { Clips: true, IsFolder: true } => "a folder can't be a clipping mask.",
            GroupLayer { Clips: true } g when g.Layers.IsEmpty || g.Layers[0] is not ShapeLayer =>
                "a clipping group's first layer must be a shape, which is the mask.",
            RectangleLayer r when !Positive(r.Width, r.Height) => "its width and height must be above zero.",
            RectangleLayer r when r.CornerRadius < Length.Zero => "its corner radius can't be negative.",
            EllipseLayer e when !Positive(e.Width, e.Height) => "its width and height must be above zero.",
            PathLayer { Mirror.Axes: MirrorAxes.None } => "it is symmetrical about no axis.",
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
        foreach (var part in text.Parts)
        {
            if (part is FieldText f && schema.Find(f.Field) is null)
            {
                return $"it shows field {f.Field}, which doesn't exist.";
            }
        }

        if (text.Paragraphs.IsEmpty)
        {
            return "it has no paragraph.";
        }

        if (text.Fit.ShrinkTo is { } shrink && !(double.IsFinite(shrink) && shrink is > 0 and < 1))
        {
            return "it may only shrink to a size between 0 and 100 %.";
        }

        if (!Enum.IsDefined(text.Fit.VerticalAlignment))
        {
            return "it has an unknown alignment.";
        }

        foreach (var paragraph in text.Paragraphs)
        {
            if (CheckTextStyle(paragraph.Style) is { } problem)
            {
                return problem;
            }
        }

        return null;
    }

    /// <summary>What is wrong with a paragraph's look, or null; used for paragraphs and paragraph styles alike.</summary>
    internal static string? CheckTextStyle(TextStyle style)
    {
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

        if (style.SpaceBefore < Length.Zero || style.SpaceAfter < Length.Zero)
        {
            return "its spacing can't be negative.";
        }

        if (!Enum.IsDefined(style.Alignment))
        {
            return "it has an unknown alignment.";
        }

        if (style.Divider is { } divider)
        {
            if (divider.Thickness <= Length.Zero || divider.Inset < Length.Zero)
            {
                return "its divider must be thicker than zero, with an inset of zero or more.";
            }

            if (CheckColour(divider.Colour) is { } dividerProblem)
            {
                return dividerProblem;
            }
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

            if (!(stop.Midpoint > 0 && stop.Midpoint < 1))
            {
                return "a gradient's midpoints must lie between its colours.";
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
            else if (clause.ProblemWith(field) is { } problem)
            {
                problems.Add($"{where}, on field \"{field.Name}\": {problem}");
            }
        }
    }

    private static bool Positive(Length width, Length height) => width > Length.Zero && height > Length.Zero;

    private static bool IsFraction(double value) => value is >= 0 and <= 1;

    // A relative path with forward slashes that stays inside the assets folder: no "..", no drive, no leading slash.
    private static bool IsAssetPath(string path) =>
        !string.IsNullOrWhiteSpace(path)
        && !path.StartsWith('/')
        && path.IndexOfAny(['\\', ':']) < 0
        && path.Split('/').All(part => part.Length > 0 && part != "." && part != "..");

    // A recipe stands alone: it is a group's inside, and everything its settings point at travels with it (ADR 0045).
    public static void CheckRecipe(LookRecipe recipe, List<string> problems)
    {
        if (string.IsNullOrWhiteSpace(recipe.Name))
        {
            problems.Add("A recipe needs a name.");
        }

        CheckGraph(recipe.Graph, "The recipe", inGroup: true, problems);
        if (recipe.Swatches.GroupBy(s => s.Id).Any(g => g.Count() > 1))
        {
            problems.Add("The recipe lists a swatch twice.");
        }

        if (recipe.Swatches.Any(s => s.Colour is SwatchColour))
        {
            problems.Add("A recipe's swatch must hold a colour, not another swatch.");
        }

        if (recipe.Fields.GroupBy(f => f.Id).Any(g => g.Count() > 1))
        {
            problems.Add("The recipe lists a field twice.");
        }

        if (recipe.Settings.GroupBy(s => s.Name).Any(g => g.Count() > 1))
        {
            problems.Add("The recipe gives its group the same setting twice.");
        }

        foreach (var problem in recipe.Settings.Select(s => CheckValue(s.Value)).OfType<string>())
        {
            problems.Add($"The recipe's own settings: {problem}");
        }

        foreach (var setting in recipe.Settings)
        {
            if (!recipe.Graph.Ports.Any(p => p.Direction == PortDirection.Input && p.Name == setting.Name))
            {
                problems.Add($"The recipe gives its group a setting \"{setting.Name}\", but the group has no such input.");
            }
        }

        var values = recipe.Values().ToList();
        foreach (var swatch in values.SelectMany(v => v.Colours()).OfType<SwatchColour>().Select(s => s.Swatch).Distinct())
        {
            if (!recipe.Swatches.Any(s => s.Id == swatch))
            {
                problems.Add($"The recipe uses swatch {swatch}, but doesn't carry it.");
            }
        }

        foreach (var field in values.OfType<FieldSetting>().Select(f => f.Field).Distinct())
        {
            if (!recipe.Fields.Any(f => f.Id == field))
            {
                problems.Add($"The recipe reads field {field}, but doesn't carry it.");
            }
        }
    }

    // The values that hold more than one thing, or point outside the look: a picture that's gone is no problem here, since the
    // node then gives nothing (ADR 0059).
    private static string? CheckValue(LookValue value) => value switch
    {
        ColoursSetting { Row: var row } when row.Any(c => !IsFraction(c.Place)) => "colours in a row must be between its ends.",
        ColoursSetting { Row: var row } when row.Zip(row.Skip(1)).Any(p => p.Second.Place < p.First.Place) => "colours in a row must be in order along it.",
        ColoursSetting { Row: var row } => row.Select(c => CheckColour(c.Colour)).FirstOrDefault(p => p is not null),
        AssetSetting { Asset: var asset } when !IsAssetPath(asset) => $"\"{asset}\" isn't a path inside the project's assets folder.",
        _ => null,
    };

    // A graph's structure: what the nodes do is the catalogue's business, and a node it doesn't know passes its input
    // through (ADR 0044). A card field that's gone is not a structural problem either: the node passes through.
    private static void CheckGraph(LookGraph graph, string where, bool inGroup, List<string> problems)
    {
        var ids = new HashSet<NodeId>();
        foreach (var node in graph.Nodes)
        {
            if (!ids.Add(node.Id))
            {
                problems.Add($"{where} has node {node.Id} twice.");
            }

            if (node.Settings.GroupBy(s => s.Name).Any(g => g.Count() > 1))
            {
                problems.Add($"{where} gives node {node.Id} the same setting twice.");
            }

            foreach (var problem in node.Settings.Select(s => CheckValue(s.Value)).OfType<string>())
            {
                problems.Add($"{where}, node {node.Id}: {problem}");
            }

            if ((node.Kind == LookGraph.GroupKind) != (node.Inner is not null))
            {
                problems.Add($"{where}: node {node.Id} must hold a graph if, and only if, it is a group.");
            }

            if (!inGroup && node.Kind is LookGraph.GroupInputKind or LookGraph.GroupOutputKind)
            {
                problems.Add($"{where}: node {node.Id} belongs inside a group.");
            }

            if (node.Inner is { } inner)
            {
                if (inner.Ports.GroupBy(p => (p.Name, p.Direction)).Any(g => g.Count() > 1))
                {
                    problems.Add($"{where}: group {node.Id} has two ports with the same name.");
                }

                CheckGraph(inner, $"{where}, inside group {node.Id}", inGroup: true, problems);
            }
        }

        if (!inGroup && !graph.Ports.IsEmpty)
        {
            problems.Add($"{where} has group ports, but isn't a group.");
        }

        var fed = new HashSet<(NodeId, string)>();
        foreach (var link in graph.Links)
        {
            if (!ids.Contains(link.From) || !ids.Contains(link.To))
            {
                problems.Add($"{where} has a wire to or from a node that doesn't exist.");
            }

            if (!fed.Add((link.To, link.Input)))
            {
                problems.Add($"{where} has two wires into input \"{link.Input}\" of node {link.To}.");
            }
        }

        if (graph.Links.Any(l => graph.Feeds(l.To, l.To)))
        {
            problems.Add($"{where} has wires in a loop.");
        }
    }
}
