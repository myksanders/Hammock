using System.Collections.Immutable;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Persistence;

namespace Hammock.Services.Layouts;

/// <summary>A layout file that couldn't be read: damaged, not a layout, or from a newer Hammock (<see cref="IsNewer"/>).</summary>
public sealed class LayoutUnreadableException : Exception
{
    public LayoutUnreadableException(string message, bool isNewer, Exception? inner = null)
        : base(message, inner) => IsNewer = isNewer;

    public LayoutUnreadableException()
    {
    }

    public LayoutUnreadableException(string message)
        : base(message)
    {
    }

    public LayoutUnreadableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Whether the file was made by a newer Hammock, so updating would open it.</summary>
    public bool IsNewer { get; }
}

/// <summary>
/// A designed template to start from (ADR 0056): a small project holding one template, with its back if it has one, and only
/// the fields, swatches, paragraph styles, fonts and pictures that template uses. <see cref="LayoutFit"/> makes it into a
/// template of another project.
/// </summary>
public sealed class StartingLayout
{
    private StartingLayout(Project project, Template front, IReadOnlyDictionary<string, byte[]> files)
    {
        Project = project;
        Front = front;
        Files = files;
    }

    public string Name => Project.Name;

    /// <summary>The project inside the layout.</summary>
    public Project Project { get; }

    /// <summary>The template a card's front is drawn with.</summary>
    public Template Front { get; }

    /// <summary>The template of the card's back, or null for none.</summary>
    public Template? Back => Project.BackOf(Front);

    /// <summary>The fonts, the pictures and the sample card's picture, by their path in the layout.</summary>
    public IReadOnlyDictionary<string, byte[]> Files { get; }

    /// <summary>A card to show the layout with when the person has none of their own yet; null for none.</summary>
    public Card? Sample => Project.Cards.Values.FirstOrDefault();

    /// <summary>The path in <see cref="Files"/> of the sample card's picture, or null for none.</summary>
    public string? SampleArt => Files.Keys.FirstOrDefault(p => !p.Contains('/', StringComparison.Ordinal));

    /// <summary>The fields the template uses, in the order the layout lists them.</summary>
    public IReadOnlyList<FieldDef> Fields => Project.Schema.Fields;

    /// <summary>
    /// A layout of <paramref name="front"/>, a template of <paramref name="project"/>, called <paramref name="name"/>. None of
    /// the project's cards go into it unless one is given as <paramref name="sample"/>.
    /// </summary>
    /// <param name="project">The project the template is in.</param>
    /// <param name="front">The template to keep.</param>
    /// <param name="name">What the layout is called.</param>
    /// <param name="fonts">The project's font files the template's text is set in: name and content.</param>
    /// <param name="picture">The content of one of the project's pictures, or null when it can't be found.</param>
    /// <param name="sample">A card of the project to show the layout with.</param>
    /// <param name="sampleArt">That card's picture: its file name (for the extension) and content.</param>
    /// <exception cref="InvalidEditException">The template can't make a layout.</exception>
    public static StartingLayout Make(
        Project project, TemplateId front, string name, IEnumerable<KeyValuePair<string, byte[]>> fonts, Func<string, byte[]?> picture,
        Card? sample = null, KeyValuePair<string, byte[]>? sampleArt = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(picture);
        var template = project.FindTemplate(front) ?? throw new KeyNotFoundException($"Template {front} doesn't exist.");
        var templates = project.BackOf(template) is { } back ? new[] { template, back } : [template];

        var used = templates.SelectMany(LayoutUses.Fields).ToHashSet();
        var schema = new Schema([.. project.Schema.Fields.Where(f => used.Contains(f.Id))]);
        var set = new CardSet(SetId.New(), name.Trim(), template.Size, template.Id);
        var linked = templates.SelectMany(t => t.Paragraphs()).Select(p => p.Linked).OfType<ParagraphStyleId>().ToHashSet();
        var styles = project.ParagraphStyles.Where(s => linked.Contains(s.Id)).ToImmutableList();
        var card = sample is null
            ? null
            : new Card(sample.Id, set.Id, [.. sample.Values.Where(v => used.Contains(v.Key))]);

        var small = Project.Create(name.Trim(), set.Name) with
        {
            Schema = schema,
            Sets = [set],
            Cards = card is null ? ImmutableSortedDictionary<CardId, Card>.Empty : ImmutableSortedDictionary<CardId, Card>.Empty.Add(card.Id, card),
            Templates = templates.ToImmutableSortedDictionary(t => t.Id, t => t),
            ParagraphStyles = styles,
            Swatches = SwatchesOf(project, templates, styles),
            Light = project.Light,
        };
        var problems = ProjectValidator.Validate(small);
        if (problems.Count > 0)
        {
            throw new InvalidEditException(problems);
        }

        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (file, bytes) in fonts)
        {
            files[$"{ProjectFormat.FontsFolder}/{Path.GetFileName(file)}"] = bytes;
        }

        foreach (var asset in templates.SelectMany(LayoutUses.Pictures).Distinct(StringComparer.Ordinal))
        {
            if (picture(asset) is { } bytes)
            {
                files[$"{ProjectFormat.AssetsFolder}/{asset}"] = bytes;
            }
        }

        if (card is not null && sampleArt is { } art)
        {
            files[LayoutFile.SampleArt + Path.GetExtension(art.Key).ToLowerInvariant()] = art.Value;
        }

        // A file of a kind a layout can't carry is left behind rather than spoiling the rest.
        return new StartingLayout(small, template, files.Where(f => LayoutFile.IsLayoutFile(f.Key)).ToDictionary(StringComparer.Ordinal));
    }

    /// <summary>Reads a layout from its file's content.</summary>
    /// <exception cref="LayoutUnreadableException">It isn't a layout, or can't be read.</exception>
    public static StartingLayout Read(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        try
        {
            var (project, files) = LayoutFile.Read(bytes);
            var fronts = project.Templates.Values.Where(t => !project.IsBack(t.Id)).ToList();
            return fronts is [var front]
                ? new StartingLayout(project, front, files)
                : throw new LayoutUnreadableException("A layout holds one template.");
        }
        catch (ProjectLoadException e)
        {
            throw new LayoutUnreadableException(e.Message, e.Problem == LoadProblem.NewerFormat, e);
        }
    }

    /// <summary>The layout as a file's content.</summary>
    public byte[] Write() => LayoutFile.Write(new LayoutContents(Project, Files));

    /// <summary>The same layout under another name.</summary>
    public StartingLayout Named(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new StartingLayout(Project with { Name = name.Trim() }, Front, Files);
    }

    // The swatches the template's colours use, and those a field can choose by name: a frame coloured from Realm needs the
    // swatch of every realm.
    private static ImmutableList<Swatch> SwatchesOf(Project project, IReadOnlyList<Template> templates, IReadOnlyList<ParagraphStyle> styles)
    {
        var used = templates.SelectMany(t => t.Colours()).Concat(styles.SelectMany(LayoutUses.Colours)).OfType<SwatchColour>().Select(s => s.Swatch).ToHashSet();
        var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in templates.SelectMany(t => t.Bindings).Where(b => LayoutUses.IsColour(b.Property)).Select(b => b.Field).Distinct())
        {
            named.UnionWith(project.Schema.Find(field)?.Choices.Select(c => c.Trim()) ?? []);
            named.UnionWith(project.Cards.Values.Select(c => c.Get(field)).OfType<TextValue>().Select(v => v.Text.Trim()));
        }

        return [.. project.Swatches.Where(s => used.Contains(s.Id) || named.Contains(s.Name.Trim()))];
    }
}
