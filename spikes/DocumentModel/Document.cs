namespace Hammock.Spikes.DocumentModel;

/// <summary>What changed between two project versions, so views refresh only what they must.</summary>
public sealed record ChangeSet(
    string Label,
    IReadOnlyList<CardId> CardsAdded,
    IReadOnlyList<CardId> CardsChanged,
    IReadOnlyList<CardId> CardsRemoved,
    bool SchemaChanged,
    IReadOnlyList<string> TemplatesChanged)
{
    public static ChangeSet Between(string label, Project before, Project after)
    {
        var added = new List<CardId>();
        var changed = new List<CardId>();
        var removed = new List<CardId>();
        if (!ReferenceEquals(before.Cards, after.Cards))
        {
            foreach (var (id, card) in after.Cards)
            {
                if (!before.Cards.TryGetValue(id, out var old))
                {
                    added.Add(id);
                }
                else if (!ReferenceEquals(old, card))
                {
                    changed.Add(id); // shared structure: unchanged cards are the very same object
                }
            }

            removed.AddRange(before.Cards.Keys.Where(id => !after.Cards.ContainsKey(id)));
        }

        var templates = ReferenceEquals(before.Templates, after.Templates)
            ? []
            : after.Templates.Where(kv => !before.Templates.TryGetValue(kv.Key, out var t) || !ReferenceEquals(t, kv.Value)).Select(kv => kv.Key)
                .Concat(before.Templates.Keys.Where(k => !after.Templates.ContainsKey(k))).ToList();

        return new ChangeSet(label, added, changed, removed, !ReferenceEquals(before.Schema, after.Schema), templates);
    }
}

/// <summary>
/// The one place project state changes. Every edit is a transaction that produces a new immutable
/// version; undo/redo move between versions. Because every feature edits through here, every feature
/// is undoable without writing undo code of its own.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "An open gesture is owned and disposed by whoever began it, not by the document.")]
public sealed class Document(Project initial)
{
    private sealed record Entry(string Label, Project Before, Project After);

    private readonly Stack<Entry> _undo = new();
    private readonly Stack<Entry> _redo = new();
    private Project _current = initial;
    // Not owned: the caller who began the gesture disposes it. This only remembers that one is open.
    private Gesture? _openGesture;

    /// <summary>The current version. Safe to read from any thread at any time: it never changes underneath you.</summary>
    public Project Current => Volatile.Read(ref _current);

    public int UndoCount => _undo.Count;
    public int RedoCount => _redo.Count;
    public string? UndoLabel => _undo.TryPeek(out var e) ? e.Label : null;

    /// <summary>Raised after every change, including undo/redo and live gesture updates.</summary>
    public event Action<ChangeSet>? Changed;

    /// <summary>One undoable step. Returning the same project means "nothing changed": no history entry.</summary>
    public void Edit(string label, Func<Project, Project> change)
    {
        if (_openGesture is not null)
        {
            throw new InvalidOperationException("Finish the current gesture before starting another edit.");
        }

        var before = Current;
        var after = change(before);
        if (ReferenceEquals(before, after))
        {
            return;
        }

        _undo.Push(new Entry(label, before, after));
        _redo.Clear();
        Publish(label, before, after);
    }

    /// <summary>
    /// A continuous interaction (dragging, scrubbing a slider): many live updates, one undo step.
    /// </summary>
    public Gesture BeginGesture(string label)
    {
        if (_openGesture is not null)
        {
            throw new InvalidOperationException("A gesture is already open.");
        }

        _openGesture = new Gesture(this, label, Current);
        return _openGesture;
    }

    public bool Undo()
    {
        if (_openGesture is not null || !_undo.TryPop(out var entry))
        {
            return false;
        }

        _redo.Push(entry);
        Publish("Undo " + entry.Label, entry.After, entry.Before);
        return true;
    }

    public bool Redo()
    {
        if (_openGesture is not null || !_redo.TryPop(out var entry))
        {
            return false;
        }

        _undo.Push(entry);
        Publish("Redo " + entry.Label, entry.Before, entry.After);
        return true;
    }

    private void Publish(string label, Project before, Project after)
    {
        Volatile.Write(ref _current, after);
        Changed?.Invoke(ChangeSet.Between(label, before, after));
    }

    public sealed class Gesture : IDisposable
    {
        private readonly Document _doc;
        private readonly string _label;
        private readonly Project _start;
        private bool _done;

        internal Gesture(Document doc, string label, Project start) => (_doc, _label, _start) = (doc, label, start);

        public void Update(Func<Project, Project> change)
        {
            ObjectDisposedException.ThrowIf(_done, this);
            var before = _doc.Current;
            var after = change(before);
            if (!ReferenceEquals(before, after))
            {
                _doc.Publish(_label, before, after);
            }
        }

        public void Commit()
        {
            ObjectDisposedException.ThrowIf(_done, this);
            _done = true;
            _doc._openGesture = null;
            if (!ReferenceEquals(_start, _doc.Current))
            {
                _doc._undo.Push(new Entry(_label, _start, _doc.Current));
                _doc._redo.Clear();
            }
        }

        /// <summary>Esc during a drag: put everything back as it was.</summary>
        public void Cancel()
        {
            if (_done)
            {
                return;
            }

            _done = true;
            _doc._openGesture = null;
            if (!ReferenceEquals(_start, _doc.Current))
            {
                _doc.Publish("Cancel " + _label, _doc.Current, _start);
            }
        }

        public void Dispose() => Cancel(); // a gesture that wasn't committed is cancelled
    }
}
