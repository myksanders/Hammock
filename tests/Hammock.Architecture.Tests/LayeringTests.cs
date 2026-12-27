using Hammock.Tests.Shared;
using System.Reflection;
using System.Xml.Linq;

namespace Hammock.Architecture.Tests;

/// <summary>
/// Dependencies point downward only: Model ← Persistence ← Services ← App, with Evaluation (on Model) and
/// Rendering and Text (each on Evaluation) beside Persistence, Imaging, Print and Gltf on Rendering, and ColourManagement on nothing. Checked twice: in what each
/// project file declares, and in what each compiled assembly actually uses (which also catches a layer
/// using one it only reaches indirectly, e.g. the app calling persistence through services' reference).
/// </summary>
public sealed class LayeringTests
{
    private static readonly Dictionary<string, Assembly> Layers = new()
    {
        ["Hammock.Model"] = typeof(Hammock.Model.ModelLayer).Assembly,
        ["Hammock.Persistence"] = typeof(Hammock.Persistence.PersistenceLayer).Assembly,
        ["Hammock.Evaluation"] = typeof(Hammock.Evaluation.EvaluationLayer).Assembly,
        ["Hammock.Rendering"] = typeof(Hammock.Rendering.RenderingLayer).Assembly,
        ["Hammock.Text"] = typeof(Hammock.Text.TextLayoutLayer).Assembly,
        ["Hammock.Imaging"] = typeof(Hammock.Imaging.ImagingLayer).Assembly,
        ["Hammock.Print"] = typeof(Hammock.Print.PrintLayer).Assembly,
        ["Hammock.Gltf"] = typeof(Hammock.Gltf.GltfLayer).Assembly,
        ["Hammock.ColourManagement"] = typeof(Hammock.ColourManagement.ColourLayer).Assembly,
        ["Hammock.Services"] = typeof(Hammock.Services.ServicesLayer).Assembly,
        ["Hammock.App"] = typeof(Hammock.App.Views.MainWindow).Assembly,
    };

    /// <summary>Which Hammock projects each project may use.</summary>
    private static readonly Dictionary<string, string[]> Allowed = new()
    {
        ["Hammock.Model"] = [],
        ["Hammock.Persistence"] = ["Hammock.Model"],
        ["Hammock.Evaluation"] = ["Hammock.Model"],
        ["Hammock.Rendering"] = ["Hammock.Model", "Hammock.Evaluation"],
        ["Hammock.Text"] = ["Hammock.Model", "Hammock.Evaluation"],
        ["Hammock.Imaging"] = ["Hammock.Model", "Hammock.Evaluation", "Hammock.Rendering"],
        ["Hammock.Print"] = ["Hammock.Model", "Hammock.Evaluation", "Hammock.Rendering", "Hammock.ColourManagement"],
        ["Hammock.Gltf"] = ["Hammock.Model", "Hammock.Evaluation", "Hammock.Rendering"],
        // Colours in, colours out: it knows nothing of cards (ADR 0040).
        ["Hammock.ColourManagement"] = [],
        // ColourManagement to check the print profiles the lead adds (ADR 0040).
        ["Hammock.Services"] = ["Hammock.Model", "Hammock.Persistence", "Hammock.Evaluation", "Hammock.ColourManagement"],
        ["Hammock.App"] = ["Hammock.Model", "Hammock.Services", "Hammock.Evaluation", "Hammock.Rendering", "Hammock.Text", "Hammock.Imaging", "Hammock.Print", "Hammock.Gltf", "Hammock.ColourManagement"],
    };

    /// <summary>Third-party packages each layer may use. Anything not listed is refused.</summary>
    private static readonly Dictionary<string, string[]> AllowedPackages = new()
    {
        ["Hammock.Model"] = [],
        ["Hammock.Persistence"] = [],
        // Markdig reads the Markdown in card data (ADR 0028).
        ["Hammock.Evaluation"] = ["Markdig"],
        ["Hammock.Rendering"] = ["SkiaSharp"],
        // Only Avalonia's text formatter and font manager (ADR 0003); SkiaSharp reads glyph outlines.
        ["Hammock.Text"] = ["Avalonia", "SkiaSharp"],
        // SkiaSharp decodes PNG, JPEG and WebP; LibTiff.NET decodes TIFF (ADR 0022).
        ["Hammock.Imaging"] = ["SkiaSharp", "BitMiracle.LibTiff.NET"],
        // Hammock writes its own PDF (ADR 0007); SkiaSharp only for the shapes and pictures it shares with Rendering.
        ["Hammock.Print"] = ["SkiaSharp"],
        // Hammock writes glTF itself (ADR 0063), from pictures Rendering has made into PNG already.
        ["Hammock.Gltf"] = [],
        // LittleCMS is native code it builds and calls itself (ADR 0040): no package.
        ["Hammock.ColourManagement"] = [],
        // Embedded git for snapshots (ADR 0015); Velopack for in-app updates (ADR 0024); Markdig for the guide (ADR 0053).
        ["Hammock.Services"] = ["LibGit2Sharp", "Velopack", "Markdig"],
        // Velopack only for the VelopackApp call that must be in Program.Main (ADR 0024).
        ["Hammock.App"] = ["Avalonia", "Avalonia.Desktop", "Avalonia.Themes.Fluent", "Avalonia.Controls.DataGrid", "CommunityToolkit.Mvvm", "Velopack"],
    };

    public static TheoryData<string> ProjectNames => [.. Allowed.Keys];

    [Theory]
    [MemberData(nameof(ProjectNames))]
    public void Project_file_references_only_lower_layers(string project)
    {
        var references = ProjectFile(project).Descendants("ProjectReference")
            .Select(r => Path.GetFileNameWithoutExtension((string)r.Attribute("Include")!))
            .ToList();

        Assert.All(references, r => Assert.Contains(r, Allowed[project]));
    }

    [Theory]
    [MemberData(nameof(ProjectNames))]
    public void Project_file_uses_only_allowed_packages(string project)
    {
        var packages = ProjectFile(project).Descendants("PackageReference")
            .Select(r => (string)r.Attribute("Include")!)
            .ToList();

        Assert.All(packages, p => Assert.Contains(p, AllowedPackages[project]));
    }

    [Theory]
    [MemberData(nameof(ProjectNames))]
    public void Compiled_code_uses_only_lower_layers(string project)
    {
        var used = Layers[project].GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(n => n.StartsWith("Hammock", StringComparison.Ordinal))
            .ToList();

        Assert.All(used, u => Assert.Contains(u, Allowed[project]));
    }

    [Theory]
    [InlineData("Hammock.Model")]
    [InlineData("Hammock.Evaluation")]
    public void Model_and_evaluation_use_no_ui_graphics_or_file_format_libraries(string project)
    {
        string[] forbidden = ["Avalonia", "SkiaSharp", "HarfBuzzSharp", "Svg", "BitMiracle", "LibGit2Sharp", "System.Text.Json"];
        var used = Layers[project].GetReferencedAssemblies().Select(a => a.Name!).ToList();

        Assert.DoesNotContain(used, u => forbidden.Any(f => u.StartsWith(f, StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("Hammock.Rendering")]
    [InlineData("Hammock.Text")]
    [InlineData("Hammock.Imaging")]
    [InlineData("Hammock.Print")]
    public void Rendering_text_imaging_and_print_use_no_ui_controls_or_file_format_libraries(string project)
    {
        string[] forbidden = ["Avalonia.Controls", "Avalonia.Desktop", "Svg", "LibGit2Sharp", "System.Text.Json"];
        var used = Layers[project].GetReferencedAssemblies().Select(a => a.Name!).ToList();

        Assert.DoesNotContain(used, u => forbidden.Any(f => u.StartsWith(f, StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("Hammock.Rendering")]
    [InlineData("Hammock.Print")]
    public void Rendering_and_print_leave_text_layout_to_the_text_layer(string project)
    {
        var used = Layers[project].GetReferencedAssemblies().Select(a => a.Name!).ToList();

        Assert.DoesNotContain(used, u => u.StartsWith("Avalonia", StringComparison.Ordinal) || u.StartsWith("HarfBuzzSharp", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Hammock.Rendering")]
    [InlineData("Hammock.Text")]
    [InlineData("Hammock.Services")]
    [InlineData("Hammock.App")]
    public void Only_the_imaging_layer_reads_tiff_files(string project)
    {
        var used = Layers[project].GetReferencedAssemblies().Select(a => a.Name!).ToList();

        Assert.DoesNotContain(used, u => u.StartsWith("BitMiracle", StringComparison.Ordinal));
    }

    [Fact]
    public void Production_code_never_references_the_spikes()
    {
        foreach (var project in Allowed.Keys)
        {
            var text = File.ReadAllText(ProjectPath(project));
            Assert.DoesNotContain("spikes", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Every_source_project_is_covered_by_these_rules()
    {
        var onDisk = Directory.GetFiles(Path.Combine(Repo.Root, "src"), "*.csproj", SearchOption.AllDirectories)
            .Select(f => Path.GetFileNameWithoutExtension(f)!)
            .Order()
            .ToList();

        Assert.Equal(Allowed.Keys.Order().ToList(), onDisk);
    }

    private static XDocument ProjectFile(string project) => XDocument.Load(ProjectPath(project));

    private static string ProjectPath(string project) => Path.Combine(Repo.Root, "src", project, project + ".csproj");
}
