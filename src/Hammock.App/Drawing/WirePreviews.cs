using Avalonia.Media.Imaging;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;
using Hammock.Rendering;

namespace Hammock.App.Drawing;

/// <summary>
/// The node panel's wire pictures, drawn in the background (ADR 0050) so changing a node never waits for them. The
/// pictures shown stay until the new ones are ready; only the last of a quick run of changes is drawn in full, and a wire
/// whose picture is the same as before isn't drawn again. Used from the UI thread.
/// </summary>
internal sealed class WirePreviews(SynchronizationContext ui)
{
    private Wanted? _next;
    private Task _worker = Task.CompletedTask;
    private bool _working;
    private bool _stopped;
    private Shown? _shown;

    /// <summary>New pictures are ready.</summary>
    public event EventHandler? Ready;

    public IReadOnlyDictionary<LookLink, Bitmap> Pictures { get; private set; } = new Dictionary<LookLink, Bitmap>();

    /// <summary>Whether pictures are being drawn, for tests.</summary>
    public bool IsDrawing => _working;

    /// <summary>
    /// Draws <paramref name="alone"/> (the card with only the looked layer) through each of <paramref name="effects"/>.
    /// Wires no longer among them lose their picture at once.
    /// </summary>
    public void Update(DisplayList alone, IReadOnlyDictionary<LookLink, Effect> effects, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(alone);
        ArgumentNullException.ThrowIfNull(effects);
        Pictures = Pictures.Where(p => effects.ContainsKey(p.Key)).ToDictionary();
        _next = new Wanted(alone, effects, sources);
        if (!_working && !_stopped)
        {
            _working = true;
            DrawNext();
        }
    }

    public void Clear()
    {
        _next = null;
        _shown = null;
        Pictures = new Dictionary<LookLink, Bitmap>();
    }

    /// <summary>Stops drawing. Once the task ends nothing here uses the project's pictures any more.</summary>
    public Task StopAsync()
    {
        _stopped = true;
        _next = null;
        return _worker;
    }

    private void DrawNext()
    {
        if (_next is not { } wanted || _stopped)
        {
            _working = false;
            return;
        }

        _next = null;
        var before = _shown;
        _worker = Task.Run(() =>
        {
            // The same layer through the same effect with the same text and pictures: the picture there already.
            var same = before is not null && before.Alone == wanted.Alone && SameSources(before.Sources, wanted.Sources) ? before : null;
            var drawn = new Dictionary<Effect, Bitmap?>();
            foreach (var effect in wanted.Effects.Values.Distinct())
            {
                drawn[effect] = same is not null && same.ByEffect.TryGetValue(effect, out var kept)
                    ? kept
                    : WirePictures.Draw(wanted.Alone, effect, wanted.Sources);
            }

            ui.Post(_ => Finish(wanted, new Shown(wanted.Alone, wanted.Sources, drawn)), null);
        });
    }

    private void Finish(Wanted wanted, Shown shown)
    {
        if (_stopped)
        {
            _working = false;
            return;
        }

        if (_next is null)
        {
            _shown = shown;
            Pictures = wanted.Effects.Where(e => shown.ByEffect[e.Value] is not null).ToDictionary(e => e.Key, e => shown.ByEffect[e.Value]!);
            Ready?.Invoke(this, EventArgs.Empty);
        }

        DrawNext();
    }

    // Sources are made anew for each drawing; what matters is whether they give the same pictures and proof.
    private static bool SameSources(IRenderSources a, IRenderSources b) =>
        ReferenceEquals(a, b) || (a is CardSources x && b is CardSources y && x.GivesTheSameAs(y));

    private sealed record Wanted(DisplayList Alone, IReadOnlyDictionary<LookLink, Effect> Effects, IRenderSources Sources);

    private sealed record Shown(DisplayList Alone, IRenderSources Sources, IReadOnlyDictionary<Effect, Bitmap?> ByEffect);
}
