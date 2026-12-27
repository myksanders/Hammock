using System.Diagnostics;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Rendering.Tests;

namespace Hammock.Print.Tests;

/// <summary>How long heavy looks take to print: measured by hand, not run with the suite.</summary>
public sealed class LookSpeedTests
{
    [Fact(Explicit = true)]
    public void Measure_printing_a_deck_with_heavy_looks()
    {
        var sources = new ReferenceCards.Sources();
        foreach (var (key, template) in new[] { BuiltInRecipes.Bevel, BuiltInRecipes.DropShadow, BuiltInRecipes.OuterGlow,
                BuiltInRecipes.FauxFoil, BuiltInRecipes.Halftone, BuiltInRecipes.WornInk, BuiltInRecipes.Letterpress, BuiltInRecipes.BrushedMetal, BuiltInRecipes.Cloth }
            .Select(k => (k, ReferenceCards.OneEffect(k))).Append(("noise per card", ReferenceCards.OneNode("picture.noise"))))
        {
            var cards = Enumerable.Range(1, 40).Select(n => CardEvaluator.Evaluate(template, ReferenceCards.Card("Unit", n))!).ToList();
            var document = new PrintDocument("Speed", DateTimeOffset.UnixEpoch, null, 300);
            var watch = Stopwatch.StartNew();
            foreach (var card in cards)
            {
                document.AddCard(card, sources);
            }

            var drawn = watch.Elapsed;
            using var file = new MemoryStream();
            document.Save(file);
            Console.Error.WriteLine($"{key}: {cards.Count} cards drawn in {drawn.TotalMilliseconds:F0} ms, saved in {(watch.Elapsed - drawn).TotalMilliseconds:F0} ms, {file.Length / 1024} KB");
        }
    }
}
