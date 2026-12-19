using Hammock.Model.Projects;

namespace Hammock.Model.Editing;

/// <summary>Why the document's current version changed.</summary>
public enum DocumentChangeKind
{
    /// <summary>An edit made a new undoable step.</summary>
    Edit,

    /// <summary>Undo went back one step.</summary>
    Undo,

    /// <summary>Redo went forward one step.</summary>
    Redo,

    /// <summary>A live update during a gesture (a drag); the step is recorded when the gesture is committed.</summary>
    GestureUpdate,

    /// <summary>A gesture was cancelled and everything went back to how it was when it began.</summary>
    GestureCancel,
}

/// <summary>A change of the document's current version, and exactly what it changed.</summary>
public sealed class DocumentChangedEventArgs(DocumentChangeKind kind, string label, Project before, Project after, ChangeSet changes) : EventArgs
{
    public DocumentChangeKind Kind { get; } = kind;

    /// <summary>
    /// The label of the edit or gesture, as given to <see cref="Document.Edit"/>. For undo and redo, it is the
    /// label of the step being undone or redone; the UI adds the words "Undo" or "Redo" in the user's language.
    /// </summary>
    public string Label { get; } = label;

    public Project Before { get; } = before;

    public Project After { get; } = after;

    /// <summary>What differs between <see cref="Before"/> and <see cref="After"/>.</summary>
    public ChangeSet Changes { get; } = changes;
}
