using Hammock.Model.Projects;

namespace Hammock.Model.Editing;

/// <summary>
/// An open project and its undo history: the one place project state changes (ADR 0008).
/// Every edit is a transaction that produces a new immutable version; undo and redo switch between
/// stored versions, so every feature is undoable without writing undo code of its own.
/// <para>
/// Edit from one thread (the UI thread). <see cref="Current"/> can be read from any thread at any time:
/// a version never changes once made, so renderers and exporters need no locks.
/// </para>
/// The undo history lasts for the session and is unlimited. Saving keeps the project, not its history.
/// </summary>
public sealed class Document
{
    private readonly Stack<Step> _undo = new();
    private readonly Stack<Step> _redo = new();
    private Project _current;
    private bool _gestureOpen; // the gesture itself is owned and disposed by whoever began it
    private bool _notifying;

    public Document(Project initial)
    {
        ArgumentNullException.ThrowIfNull(initial);
        _current = initial;
    }

    /// <summary>Raised after every change of <see cref="Current"/>: edits, undo, redo and live gesture updates.</summary>
    public event EventHandler<DocumentChangedEventArgs>? Changed;

    /// <summary>Raised when what Undo and Redo would do changes, e.g. to update their menu labels.</summary>
    public event EventHandler? HistoryChanged;

    /// <summary>The current version. Safe to read from any thread: it never changes underneath you.</summary>
    public Project Current => Volatile.Read(ref _current);

    /// <summary>False while a gesture is open: it must be committed or cancelled first.</summary>
    public bool CanUndo => !_gestureOpen && _undo.Count > 0;

    public bool CanRedo => !_gestureOpen && _redo.Count > 0;

    /// <summary>The label of the step Undo would undo, such as "Rename card"; null if there is none.</summary>
    public string? UndoLabel => CanUndo ? _undo.Peek().Label : null;

    public string? RedoLabel => CanRedo ? _redo.Peek().Label : null;

    public int UndoCount => _undo.Count;

    public int RedoCount => _redo.Count;

    public bool IsGestureOpen => _gestureOpen;

    /// <summary>
    /// Makes one undoable step labelled <paramref name="label"/> (e.g. "Rename card"). If the change
    /// throws or breaks a rule, nothing changes and the exception is passed on. A change that changes
    /// nothing adds no step.
    /// </summary>
    /// <returns>Whether anything changed.</returns>
    public bool Edit(string label, Action<Transaction> change)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(change);
        EnsureNotNotifying();
        if (_gestureOpen)
        {
            throw new InvalidOperationException("Commit or cancel the open gesture before making another edit.");
        }

        var before = Current;
        var (after, changes) = Run(before, change);
        if (changes.IsEmpty)
        {
            return false;
        }

        _undo.Push(new Step(label, before, after, changes));
        _redo.Clear();
        Publish(DocumentChangeKind.Edit, label, before, after, changes);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// Starts a continuous interaction, such as dragging or scrubbing a slider: many live updates that
    /// become one undo step when committed. Disposing a gesture that was not committed cancels it.
    /// </summary>
    public Gesture BeginGesture(string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        EnsureNotNotifying();
        if (_gestureOpen)
        {
            throw new InvalidOperationException("A gesture is already open.");
        }

        var gesture = new Gesture(this, label, Current);
        _gestureOpen = true;
        HistoryChanged?.Invoke(this, EventArgs.Empty); // undo and redo are unavailable until it ends
        return gesture;
    }

    /// <summary>Goes back one step. Returns false if there is nothing to undo or a gesture is open.</summary>
    public bool Undo()
    {
        EnsureNotNotifying();
        if (!CanUndo)
        {
            return false;
        }

        var step = _undo.Pop();
        _redo.Push(step);
        Publish(DocumentChangeKind.Undo, step.Label, step.After, step.Before, step.Changes.Inverse());
        HistoryChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Goes forward one undone step. Returns false if there is nothing to redo or a gesture is open.</summary>
    public bool Redo()
    {
        EnsureNotNotifying();
        if (!CanRedo)
        {
            return false;
        }

        var step = _redo.Pop();
        _undo.Push(step);
        Publish(DocumentChangeKind.Redo, step.Label, step.Before, step.After, step.Changes);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private static (Project After, ChangeSet Changes) Run(Project before, Action<Transaction> change, Touches? accumulate = null)
    {
        var transaction = new Transaction(before);
        try
        {
            change(transaction);
        }
        catch
        {
            transaction.Abandon();
            throw;
        }

        var after = transaction.Finish();
        var changes = ChangeSet.Between(before, after, transaction.Touched);
        if (changes.IsEmpty)
        {
            return (before, ChangeSet.None); // keep the very same version: nothing observable changed
        }

        accumulate?.Add(transaction.Touched);
        return (after, changes);
    }

    private void Publish(DocumentChangeKind kind, string label, Project before, Project after, ChangeSet changes)
    {
        Volatile.Write(ref _current, after);
        _notifying = true;
        try
        {
            Changed?.Invoke(this, new DocumentChangedEventArgs(kind, label, before, after, changes));
        }
        finally
        {
            _notifying = false;
        }
    }

    private void EnsureNotNotifying()
    {
        if (_notifying)
        {
            throw new InvalidOperationException("The document cannot be changed while it is reporting a change.");
        }
    }

    private sealed record Step(string Label, Project Before, Project After, ChangeSet Changes);

    /// <summary>
    /// A continuous interaction in progress. Each <see cref="Update"/> changes the document live; <see cref="Commit"/>
    /// records everything since the start as one undo step; <see cref="Cancel"/> (Esc) puts it all back.
    /// </summary>
    public sealed class Gesture : IDisposable
    {
        private readonly Document _document;
        private readonly Project _start;
        private readonly Touches _touched = new();
        private bool _done;

        internal Gesture(Document document, string label, Project start)
        {
            _document = document;
            Label = label;
            _start = start;
        }

        public string Label { get; }

        /// <summary>One live change, e.g. one frame of a drag. Not an undo step of its own.</summary>
        public void Update(Action<Transaction> change)
        {
            ArgumentNullException.ThrowIfNull(change);
            ObjectDisposedException.ThrowIf(_done, this);
            _document.EnsureNotNotifying();
            var before = _document.Current;
            var (after, changes) = Run(before, change, _touched);
            if (!changes.IsEmpty)
            {
                _document.Publish(DocumentChangeKind.GestureUpdate, Label, before, after, changes);
            }
        }

        /// <summary>Ends the gesture, recording everything it changed as one undo step.</summary>
        /// <returns>Whether anything changed, and so whether a step was recorded.</returns>
        public bool Commit()
        {
            ObjectDisposedException.ThrowIf(_done, this);
            _document.EnsureNotNotifying();
            _done = true;
            _document._gestureOpen = false;
            var end = _document.Current;
            var changes = ChangeSet.Between(_start, end, _touched);
            if (!changes.IsEmpty)
            {
                _document._undo.Push(new Step(Label, _start, end, changes));
                _document._redo.Clear();
            }
            else
            {
                // Everything it touched is back as it was: keep the very start version, with no step.
                Volatile.Write(ref _document._current, _start);
            }

            _document.HistoryChanged?.Invoke(_document, EventArgs.Empty);
            return !changes.IsEmpty;
        }

        /// <summary>Ends the gesture and restores the version from before it began, with no undo step.</summary>
        public void Cancel()
        {
            if (_done)
            {
                return;
            }

            _document.EnsureNotNotifying();
            _done = true;
            _document._gestureOpen = false;
            var end = _document.Current;
            if (!ReferenceEquals(end, _start))
            {
                _document.Publish(DocumentChangeKind.GestureCancel, Label, end, _start, ChangeSet.Between(end, _start, _touched));
            }

            _document.HistoryChanged?.Invoke(_document, EventArgs.Empty);
        }

        /// <summary>A gesture that was not committed is cancelled.</summary>
        public void Dispose() => Cancel();
    }
}
