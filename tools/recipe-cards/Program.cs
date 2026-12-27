using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using Hammock.RecipeCards;
using Hammock.RecipeCards.Cards;

// What it does: README.md, beside this file.
AppBuilder.Configure<Application>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
var root = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(root, "Hammock.slnx")))
{
    root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("Run this from Hammock's repository.");
}

var project = Path.Combine(root, Deck.Folder);
Deck.Write(project, Deck.Files(AllCards.List));
Console.WriteLine($"Wrote {AllCards.List.Count} cards to {project}");
if (args is ["pictures", var folder, .. var rest])
{
    var dpi = rest is [var first, ..] && double.TryParse(first, out var given) ? given : 150;
    var drawn = rest.Contains("pdf") ? Pictures.PdfAsync(project, folder) : Pictures.WriteAsync(project, folder, dpi, [.. rest.Where(r => r != "ink" && !double.TryParse(r, out _))], rest.Contains("ink"));
    while (!drawn.IsCompleted)
    {
        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(1);
    }

    await drawn;
    Console.WriteLine($"Drew them in {Path.GetFullPath(folder)}");
}
