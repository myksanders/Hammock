using System.Diagnostics.CodeAnalysis;

namespace Hammock.Model.Editing;

/// <summary>
/// The open project and its undo history: the one place a project changes.
/// </summary>
/// <remarks>
/// <para>Every change is an edit: a labelled transaction (<see cref="Edit"/>) that either succeeds completely,
/// passes the project's rules, and becomes one undo step, or changes nothing. Undo and redo swap whole
/// versions, so they restore exactly what was there (ADR 0008).</para>
/// <para>Changes are made on the thread that created the document (the UI thread); a change from any other
/// thread throws. <see cref="Current"/> can be read from any thread at any time without locks: it is always
/// one complete, valid version.</para>
/// </remarks>
[SuppressMessage("Design", "CA1001", Justification = "The caller of BeginGesture owns and disposes the gesture; the document only tracks it.")]
public sealed class Document
{
    private readonly Stack<Entry> _undo = new();
    private readonly Stack<Entry> _redo = new();
    private readonly int _ownerThread = Environment.CurrentManagedThreadId;
    private volatile Project _current;
    private bool _publishing;
    private Gesture? _gesture;

    public Document(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var problems = ProjectValidator.Validate(project);
        if (problems.Count > 0)
        {
            throw new InvalidEditException(problems);
        }

        _current = project;
    }

    /// <summary>Raised after every change to <see cref="Current"/>, with exactly what changed.</summary>
    public event EventHandler<ChangeSet>? Changed;

    /// <summary>Raised when what can be undone or redone changes.</summary>
    public event EventHandler? HistoryChanged;

    /// <summary>The current version. Safe to read from any thread.</summary>
    public Project Current => _current;

    /// <summary>Goes up by one with every published change, undo and redo included.</summary>
    public long Revision { get; private set; }

    public bool CanUndo => _undo.Count > 0 && _gesture is null;

    public bool CanRedo => _redo.Count > 0 && _gesture is null;

    /// <summary>The label of the edit <see cref="Undo"/> would undo, e.g. "Rename card".</summary>
    public string? UndoLabel => _undo.TryPeek(out var e) ? e.Changes.Label : null;

    public string? RedoLabel => _redo.TryPeek(out var e) ? e.Changes.Label : null;

    public int UndoCount => _undo.Count;

    public int RedoCount => _redo.Count;

    /// <summary>True while a gesture is open; plain edits, undo and redo wait until it ends.</summary>
    public bool InGesture => _gesture is not null;

    /// <summary>
    /// Makes one edit. Returns false if it changed nothing (nothing is recorded). If <paramref name="edit"/>
    /// throws, nothing changes and the exception propagates; if the result breaks the project's rules,
    /// nothing changes and <see cref="InvalidEditException"/> is thrown.
    /// </summary>
    public bool Edit(string label, Action<Transaction> edit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(edit);
        CheckCanChange();
        if (_gesture is { MergesEdits: true } merging)
        {
            return merging.Merge(label, edit);
        }

        if (_gesture is not null)
        {
            throw new InvalidOperationException("Finish the open gesture before making another edit.");
        }

        if (Run(label, ChangeKind.Edit, edit) is not { } changes)
        {
            return false;
        }

        _redo.Clear();
        _undo.Push(new Entry(changes));
        Apply(changes);
        OnHistoryChanged();
        return true;
    }

    public void Undo()
    {
        CheckCanChange();
        if (!CanUndo)
        {
            throw new InvalidOperationException("There is nothing to undo.");
        }

        var entry = _undo.Pop();
        _redo.Push(entry);
        Apply(entry.Changes.Inverse(ChangeKind.Undo));
        OnHistoryChanged();
    }

    public void Redo()
    {
        CheckCanChange();
        if (!CanRedo)
        {
            throw new InvalidOperationException("There is nothing to redo.");
        }

        var entry = _redo.Pop();
        _undo.Push(entry);
        Apply(entry.Changes with { Kind = ChangeKind.Redo });
        OnHistoryChanged();
    }

    /// <summary>
    /// Starts a gesture: a drag, a slider, typing in a field. Its updates show live, and when it is committed
    /// they become a single undo step. Cancelling or disposing it without committing reverts them. Merged edits still
    /// open (<see cref="MergeEdits"/>) are committed first: a new drag means they are over.
    /// </summary>
    public Gesture BeginGesture(string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        CheckCanChange();
        if (_gesture is { MergesEdits: true } merged)
        {
            merged.Commit();
        }

        if (_gesture is not null)
        {
            throw new InvalidOperationException("A gesture is already open.");
        }

        _gesture = new Gesture(this, label, _current);
        OnHistoryChanged();
        return _gesture;
    }

    /// <summary>
    /// Starts a gesture made of ordinary edits, such as dragging a number box, whose every step goes through the same
    /// command a typed value does. While it is open, <see cref="Edit"/> shows each edit live instead of recording it;
    /// committing records them all as one undo step, under the first edit's label.
    /// </summary>
    public Gesture MergeEdits()
    {
        CheckCanChange();
        if (_gesture is not null)
        {
            throw new InvalidOperationException("A gesture is already open.");
        }

        _gesture = new Gesture(this, null, _current);
        OnHistoryChanged();
        return _gesture;
    }

    private ChangeSet? Run(string label, ChangeKind kind, Action<Transaction> edit, Touched? also = null)
    {
        var before = _current;
        var transaction = new Transaction(before);
        edit(transaction);
        if (transaction.Touched.IsEmpty || ReferenceEquals(transaction.Project, before))
        {
            return null;
        }

        also?.UnionWith(transaction.Touched);
        var changes = ChangeSet.Between(label, kind, before, transaction.Project, transaction.Touched);
        if (changes.IsEmpty)
        {
            return null;
        }

        var problems = ProjectValidator.Validate(changes.After, changes);
        return problems.Count > 0 ? throw new InvalidEditException(problems) : changes;
    }

    private void Apply(ChangeSet changes)
    {
        _current = changes.After;
        Revision++;
        var published = changes with { Revision = Revision };
        _publishing = true;
        try
        {
            Changed?.Invoke(this, published);
        }
        finally
        {
            _publishing = false;
        }
    }

    private void OnHistoryChanged()
    {
        _publishing = true;
        try
        {
            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            _publishing = false;
        }
    }

    private void CheckCanChange()
    {
        if (Environment.CurrentManagedThreadId != _ownerThread)
        {
            throw new InvalidOperationException("A document can only be changed on the thread that created it.");
        }

        if (_publishing)
        {
            throw new InvalidOperationException("A document can't be changed while it is announcing a change.");
        }
    }

    /// <summary>A gesture in progress; see <see cref="BeginGesture"/>.</summary>
    public sealed class Gesture : IDisposable
    {
        private readonly Document _document;
        private readonly Project _start;
        private readonly Touched _touched = new();

        private string? _label;

        internal Gesture(Document document, string? label, Project start)
        {
            _document = document;
            _label = label;
            MergesEdits = label is null;
            _start = start;
        }

        /// <summary>The undo step's label; for merged edits, the first edit's (empty until there is one).</summary>
        public string Label => _label ?? "";

        /// <summary>Made by <see cref="MergeEdits"/>: plain edits join it.</summary>
        internal bool MergesEdits { get; }

        public bool IsOpen => ReferenceEquals(_document._gesture, this);

        /// <summary>Applies one live update. If it throws or breaks a rule, the gesture stays as it was.</summary>
        public bool Update(Action<Transaction> edit)
        {
            ArgumentNullException.ThrowIfNull(edit);
            CheckOpen();
            var changes = _document.Run(Label, ChangeKind.GestureUpdate, edit, _touched);
            if (changes is null)
            {
                return false;
            }

            _document.Apply(changes);
            return true;
        }

        internal bool Merge(string label, Action<Transaction> edit)
        {
            _label ??= label;
            return Update(edit);
        }

        /// <summary>Ends the gesture, recording its net effect as one undo step (or nothing, if it had none).</summary>
        public void Commit()
        {
            CheckOpen();
            var changes = ChangeSet.Between(Label, ChangeKind.Edit, _start, _document._current, _touched);
            _document._gesture = null;
            if (!changes.IsEmpty)
            {
                _document._redo.Clear();
                _document._undo.Push(new Entry(changes));
            }

            _document.OnHistoryChanged();
        }

        /// <summary>Ends the gesture and reverts every update it made.</summary>
        public void Cancel()
        {
            CheckOpen();
            var changes = ChangeSet.Between(Label, ChangeKind.GestureCancel, _document._current, _start, _touched);
            _document._gesture = null;
            if (!changes.IsEmpty)
            {
                _document.Apply(changes);
            }

            _document.OnHistoryChanged();
        }

        /// <summary>Cancels the gesture if it is still open, so an interrupted gesture leaves no trace.</summary>
        public void Dispose()
        {
            if (IsOpen)
            {
                Cancel();
            }
        }

        private void CheckOpen()
        {
            _document.CheckCanChange();
            if (!IsOpen)
            {
                throw new InvalidOperationException("This gesture has already ended.");
            }
        }
    }

    private sealed record Entry(ChangeSet Changes);
}
