using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Rendering;
using Hammock.Rendering.Space;

namespace Hammock.App.Drawing;

/// <summary>A card as the 3D window is to show it: its sides, evaluated and laid out, and what it is made of. No back is a blank one.</summary>
internal sealed record WantedCard(DisplayList Front, CardSources FrontSources, DisplayList? Back, CardSources BackSources, ProjectFinishes Stock);

/// <summary>
/// Draws a card's sides for the 3D window in the background: roughly at once, so that the window keeps up with a layer being dragged, and finely
/// as soon as nothing changes for a moment. The newest card wins; one that is overtaken is never shown. Belongs to the UI thread.
/// </summary>
internal sealed class CardFaces
{
    /// <summary>Resolution of the first, rough drawing.</summary>
    public const double RoughDpi = 130;

    /// <summary>How long nothing may change before the fine drawing starts.</summary>
    public static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(250);

    // The resolutions sides are drawn at, so that zooming a little doesn't draw them again.
    private static readonly double[] Steps = [300, 450, 600, 900];

    // Used by the drawing in the background, a rough and a fine one at once at most.
    private readonly Dictionary<(bool IsBack, double Dpi), (DisplayList? List, CardSources Sources, ProjectFinishes Stock, CardFace Face)> _kept = [];
    private WantedCard? _card;
    private double _dpi = Steps[0];
    private bool _roughDone;
    private bool _fineDone = true;
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task _work = Task.CompletedTask;
    private Task _fine = Task.CompletedTask;
    private bool _stopped;

    /// <summary>A card is drawn, roughly or finely.</summary>
    public event EventHandler<CardBody>? Drawn;

    /// <summary>Whether everything asked for has been drawn finely, for whoever waits for it.</summary>
    public bool IsDone => _work.IsCompleted;

    /// <summary>Draws <paramref name="card"/> instead of whatever is being drawn.</summary>
    public void Show(WantedCard card)
    {
        _card = card;
        _roughDone = false;
        Start();
    }

    /// <summary>The window shows so many pixels a millimetre of the card now.</summary>
    public void SetDetail(double pixelsPerMillimetre)
    {
        var wanted = pixelsPerMillimetre * 25.4;
        var dpi = Array.Find(Steps, s => s >= wanted * 0.9);
        dpi = dpi == 0 ? Steps[^1] : dpi;

        // What is finer than needed does no harm.
        if (dpi > _dpi)
        {
            _dpi = dpi;
            if (_card is not null)
            {
                Start();
            }
        }
    }

    /// <summary>Stops drawing; done when nothing uses the project any more.</summary>
    public async Task StopAsync()
    {
        _stopped = true;
        _changed.TrySetResult();
        await _work;
        await _fine;
    }

    /// <summary>The card shown, drawn at least so finely, for a picture file.</summary>
    public async Task<CardBody?> AtLeastAsync(double pixelsPerMillimetre)
    {
        SetDetail(pixelsPerMillimetre);
        await _work;
        return _card is { } card && !_stopped ? await Task.Run(() => Body(card, _dpi)) : null;
    }

    private void Start()
    {
        _fineDone = false;
        _changed.TrySetResult();
        if (_work.IsCompleted && !_stopped)
        {
            _work = RunAsync();
        }
    }

    private async Task RunAsync()
    {
        while (!_fineDone && !_stopped && _card is { } card)
        {
            var change = _changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!_roughDone)
            {
                _roughDone = true;
                var rough = await Task.Run(() => Body(card, RoughDpi));
                if (!_stopped)
                {
                    // Even when a newer one is waiting: it is newer than what the window shows.
                    Drawn?.Invoke(this, rough);
                }
            }

            // A fine drawing takes a second or so. A change doesn't wait for it, but two aren't made at once.
            await Task.WhenAny(Task.WhenAll(_fine, Task.Delay(Pause)), change.Task);
            if (change.Task.IsCompleted)
            {
                continue;
            }

            var dpi = _dpi;
            var fine = Task.Run(() => Body(card, dpi));
            _fine = fine;
            await Task.WhenAny(fine, change.Task);
            if (!change.Task.IsCompleted)
            {
                _fineDone = true;
                Drawn?.Invoke(this, await fine);
            }
        }
    }

    private CardBody Body(WantedCard card, double dpi)
    {
        CardFace? front = null, back = null;
        Parallel.Invoke(
            () => front = Face(false, card.Front, card.FrontSources, card.Stock, dpi),
            () => back = Face(true, card.Back, card.BackSources, card.Stock, dpi));
        return new CardBody(card.Front.Size, card.Stock.Corners, card.Stock.Thickness, front!, back!);
    }

    // A side that hasn't changed since the last time isn't drawn again: the back, mostly.
    private CardFace Face(bool isBack, DisplayList? list, CardSources sources, ProjectFinishes stock, double dpi)
    {
        lock (_kept)
        {
            if (_kept.TryGetValue((isBack, dpi), out var kept) && kept.Stock == stock && Equals(kept.List, list) && kept.Sources.GivesTheSameAs(sources))
            {
                return kept.Face;
            }
        }

        var face = list is null ? CardFace.Blank(stock) : CardFace.Of(CardMaps.Draw(list, dpi, sources));
        lock (_kept)
        {
            // One rough and one fine drawing of each side; the rest would only fill the memory.
            foreach (var old in _kept.Keys.Where(k => k.IsBack == isBack && k.Dpi > RoughDpi == dpi > RoughDpi).ToList())
            {
                _kept.Remove(old);
            }

            _kept[(isBack, dpi)] = (list, sources, stock, face);
        }

        return face;
    }
}
