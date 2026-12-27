using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.ColourManagement;
using Hammock.Model.Templates;
using Hammock.Persistence;
using Hammock.Rendering;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;
using SkiaSharp;

namespace Hammock.App.Tests;

/// <summary>Phase 4 step 7: View > Proof Colours shows the canvas and thumbnails as a print profile prints them.</summary>
public sealed class SoftProofTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private static string TestProfile(string name) => Path.Combine(AppContext.BaseDirectory, "TestData", name);

    [Fact]
    public void Proofed_colours_follow_the_pdfs_rules()
    {
        using var printing = OutputProfile.Load(File.ReadAllBytes(TestProfile("hammock-test-cmyk.icc")));
        using var proof = new ScreenProof("test.icc", OutputProfile.Load(File.ReadAllBytes(TestProfile("hammock-test-cmyk.icc"))));

        // CMYK shows as its inks print, through the profile: not the simple screen formula.
        var cmyk = new CmykColour(0, 100, 100, 0);
        var (r, g, b) = printing.ToSrgb(new Cmyk(0, 1, 1, 0));
        AssertColour((r, g, b), proof.Show(cmyk));

        // RGB goes to ink and back; pure RGB black is black ink alone, as the PDF prints it.
        var green = new RgbColour(0, 255, 0);
        AssertColour(printing.ToSrgb(printing.FromSrgb(0, 1, 0)), proof.Show(green));
        AssertColour(printing.ToSrgb(new Cmyk(0, 0, 0, 1)), proof.Show(new RgbColour(0, 0, 0)));
        Assert.Equal(0.5f, proof.Show(green, 0.5).Alpha);
    }

    [Fact]
    public void A_proofed_picture_keeps_its_transparency_and_is_worked_out_once()
    {
        using var proof = new ScreenProof("test.icc", OutputProfile.Load(File.ReadAllBytes(TestProfile("hammock-test-cmyk.icc"))));
        using var bitmap = new SKBitmap(new SKImageInfo(2, 1, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        bitmap.SetPixel(0, 0, new SKColor(0, 255, 0, 255));
        bitmap.SetPixel(1, 0, new SKColor(0, 255, 0, 0));
        var picture = new SourceImage(SKImage.FromBitmap(bitmap), 150);

        var proofed = proof.Picture(picture);

        Assert.Same(proofed, proof.Picture(picture));
        Assert.Equal(150, proofed.PixelsPerInch);
        using var pixels = SKBitmap.FromImage(proofed.Image);
        using var printing = OutputProfile.Load(File.ReadAllBytes(TestProfile("hammock-test-cmyk.icc")));
        byte[] green = [0, 255, 0];
        printing.ProofPictures(green, green); // pictures print perceptually, as the PDF converts them
        Assert.Equal(new SKColor(green[0], green[1], green[2], 255), pixels.GetPixel(0, 0));
        Assert.Equal(0, pixels.GetPixel(1, 0).Alpha);
    }

    [AvaloniaFact]
    public async Task Proof_colours_lists_the_projects_profiles_and_proofs_the_canvas_until_turned_off()
    {
        var path = ProjectOnDisk.Sample(_temp, cards: 2);
        var dialogs = new FakeDialogs();
        var vm = new MainWindowViewModel(dialogs, new RecentProjects(_temp.Sub("recent.json")));
        var window = new MainWindow { DataContext = vm };
        window.Show();
        await vm.OpenAsync(path);
        Dispatcher.UIThread.RunJobs();
        var project = vm.Project!;

        // No profiles yet: Off, and a hint.
        Assert.Equal([Strings.Proof_Off, Strings.Proof_None], project.ProofChoices.Select(c => c.Label));
        Assert.False(project.ProofChoices[1].IsEnabled);
        Assert.Null(project.ProofLabel);

        var folder = Directory.CreateDirectory(Path.Combine(project.Session.Path, ProjectFormat.ProfilesFolder)).FullName;
        File.Copy(TestProfile("hammock-test-cmyk.icc"), Path.Combine(folder, "shop_coated.icc"));
        project.RefreshProofChoices();
        Assert.Equal([Strings.Proof_Off, "shop__coated.icc"], project.ProofChoices.Select(c => c.Label)); // _ isn't an access key
        Assert.True(project.ProofChoices[0].IsChecked);

        var changed = 0;
        project.ShownAsChanged += (_, _) => changed++;
        project.ProofChoices[1].Choose.Execute(null);

        Assert.Equal(1, changed);
        Assert.Equal(Wording.Format(Strings.Proof_Label, "shop_coated.icc"), project.ProofLabel);
        Assert.True(project.ProofChoices[1].IsChecked);
        Assert.Same(project.Proof, project.Prepare(Blank).Proof); // what the canvas and thumbnails draw with

        // Off again: screen colours.
        project.ProofChoices[0].Choose.Execute(null);
        Assert.Null(project.ProofLabel);
        Assert.Null(project.Prepare(Blank).Proof);

        // A profile that's gone stops proofing with it.
        project.ProofWith("shop_coated.icc");
        File.Delete(Path.Combine(folder, "shop_coated.icc"));
        project.RefreshProofChoices();
        Assert.Null(project.Proof);
        Assert.Equal(Strings.Proof_Off, project.ProofChoices[0].Label);

        await vm.DisposeAsync();
        window.Close();
    }

    private static readonly Evaluation.DisplayList Blank = new(new Model.Units.PhysicalSize(Model.Units.Length.From(63m, Model.Units.LengthUnit.Millimetre), Model.Units.Length.From(88m, Model.Units.LengthUnit.Millimetre)), Model.Units.Length.Zero, []);

    private static void AssertColour((double R, double G, double B) expected, SKColorF actual)
    {
        Assert.Equal(expected.R, actual.Red, 3);
        Assert.Equal(expected.G, actual.Green, 3);
        Assert.Equal(expected.B, actual.Blue, 3);
    }
}
