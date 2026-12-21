using System.Diagnostics;
using Hammock.App.ViewModels;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Editing;

namespace Hammock.App.Drawing;

/// <summary>A text frame on a card whose text doesn't fit, even at the smallest size it may shrink to.</summary>
internal sealed record OversetFrame(LayerId Layer, string Name);

/// <summary>
/// Which cards have text that doesn't fit (overset), for the marks in the grid and gallery and the Problems list. Every
/// card of the project is drawn and its text laid out a few at a time on the UI thread, where the typesetter lives,
/// between other work, so the screen stays responsive. A card is checked again only when what it shows changed, or the
/// fonts did.
/// </summary>
internal sealed class TextChecks
{
    // How long one turn may take before handing the thread back.
    private static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(12);

    private readonly ProjectViewModel _project;
    private readonly SynchronizationContext _ui;
    private readonly Dictionary<CardId, (DisplayList? Drawing, int Version)> _checked = [];
    private readonly Dictionary<CardId, IReadOnlyList<OversetFrame>> _overset = [];
    private readonly Queue<CardId> _todo = [];
    private TaskCompletionSource _idle = NewIdle();
    private bool _running;
    private bool _stopped;
    private int _version;

    public TextChecks(ProjectViewModel project, SynchronizationContext ui)
    {
        _project = project;
        _ui = ui;
        _idle.SetResult();
    }

    /// <summary>A card's result changed: it now has overset text, or no longer has.</summary>
    public event EventHandler<CardId>? Changed;

    /// <summary>Done when every card has been checked; for tests and for showing "checking…".</summary>
    public Task Idle => _idle.Task;

    /// <summary>Whether cards are still waiting to be checked.</summary>
    public bool IsChecking => _running;

    /// <summary>The overset frames of <paramref name="card"/>, empty when it has none or wasn't checked yet.</summary>
    public IReadOnlyList<OversetFrame> Overset(CardId card) => _overset.GetValueOrDefault(card) ?? [];

    /// <summary>Every card with overset text, as checked so far.</summary>
    public IReadOnlyCollection<CardId> OversetCards => _overset.Keys;

    /// <summary>The fonts changed: every card is checked again.</summary>
    public void FontsChanged()
    {
        _version++;
        Update();
    }

    /// <summary>
    /// Checks the cards whose look may have changed: only the cards <paramref name="changes"/> touched when it changed
    /// nothing else, otherwise all of them, skipping those whose drawing is the same.
    /// </summary>
    public void Update(ChangeSet? changes = null)
    {
        if (_stopped)
        {
            return;
        }

        var cards = _project.Document.Current.Cards;
        foreach (var gone in _overset.Keys.Where(id => !cards.ContainsKey(id)).ToList())
        {
            _overset.Remove(gone);
            Changed?.Invoke(this, gone);
        }

        foreach (var gone in _checked.Keys.Where(id => !cards.ContainsKey(id)).ToList())
        {
            _checked.Remove(gone);
        }

        IEnumerable<CardId> todo = changes is not null && OnlyCards(changes)
            ? changes.Cards.Added.Concat(changes.Cards.Changed).Where(cards.ContainsKey)
            : cards.Keys;
        if (changes is null || !OnlyCards(changes))
        {
            _todo.Clear();
        }

        foreach (var id in todo)
        {
            _todo.Enqueue(id);
        }

        if (!_running)
        {
            _running = true;
            if (_idle.Task.IsCompleted)
            {
                _idle = NewIdle();
            }

            _ui.Post(_ => Step(), null);
        }
    }

    /// <summary>Stops checking: the project is closing.</summary>
    public void Stop()
    {
        _stopped = true;
        _todo.Clear();
        _running = false;
        _idle.TrySetResult();
    }

    private void Step()
    {
        if (_stopped)
        {
            return;
        }

        var clock = Stopwatch.StartNew();
        var project = _project.Document.Current;
        while (_todo.Count > 0 && clock.Elapsed < Budget)
        {
            var id = _todo.Dequeue();
            if (project.Cards.TryGetValue(id, out var card))
            {
                Check(project, card);
            }
        }

        if (_todo.Count > 0)
        {
            _ui.Post(_ => Step(), null);
            return;
        }

        _running = false;
        _idle.TrySetResult();
    }

    private void Check(Project project, Card card)
    {
        var drawing = CardEvaluator.Evaluate(project, card, ProjectViewModel.ArtNames);
        if (_checked.TryGetValue(card.Id, out var was) && was.Version == _version && Equals(was.Drawing, drawing))
        {
            return;
        }

        _checked[card.Id] = (drawing, _version);
        List<OversetFrame> found = drawing is null ? [] : Find(project, card, drawing);
        var before = Overset(card.Id);
        if (found.SequenceEqual(before))
        {
            return;
        }

        if (found.Count == 0)
        {
            _overset.Remove(card.Id);
        }
        else
        {
            _overset[card.Id] = found;
        }

        Changed?.Invoke(this, card.Id);
    }

    // The frames that don't fit, named as the card's template names them.
    private List<OversetFrame> Find(Project project, Card card, DisplayList drawing)
    {
        var template = project.FindSet(card.Set)?.TemplateFor(card) is { } t ? project.FindTemplate(t) : null;
        return
        [
            .. _project.Typesetter.Layout(drawing)
                .Where(f => f.Set.Overset && f.Frame.Text.Layer is not null)
                .Select(f => f.Frame.Text.Layer!.Value)
                .Distinct()
                .Select(layer => new OversetFrame(layer, template?.FindLayer(layer)?.Name ?? string.Empty)),
        ];
    }

    // Whether only cards changed, so no other card can look different.
    private static bool OnlyCards(ChangeSet changes) =>
        (changes with { Cards = new KeyChanges<CardId>([], [], []) }).IsEmpty;

    private static TaskCompletionSource NewIdle() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
