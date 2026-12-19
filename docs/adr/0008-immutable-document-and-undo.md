# 0008. The project is one immutable tree; undo restores earlier versions

- **Status:** Accepted — confirmed by the document-model spike
- **Date:** 2026-12-15

## Context
Everything in Hammock must be undoable, from the first feature. The usual alternative, a "command"
per feature that knows how to reverse itself, means every feature writes its own undo code, and one
mistake corrupts the history. Rendering also runs in the background, so readers need a consistent
view of the project while the user keeps editing.

## Decision
- The whole project (schema, cards, templates and their layer trees) is one tree of immutable
  records and immutable collections. A change builds a new tree that shares every unchanged part
  with the old one.
- All changes go through `Document.Edit(label, change)`. The document keeps the version before and
  after each edit. Undo and redo switch between stored versions; no feature writes undo code.
- Continuous gestures (dragging, scrubbing a slider) update the document live and become one undo
  step on release; cancelling (Esc) restores the start with no history entry.
- Readers (renderers, exporters, search) take `Document.Current` and use it without locks; it can
  never change underneath them.

## Consequences
- Undo is correct by construction for every feature, including bulk edits, schema changes and layer moves.
- History is cheap: about 2 KB per step in the spike (structural sharing), so a long session's full
  history fits in tens of megabytes.
- Edits that change something must create new records rather than mutate; the compiler enforces this.
- Change notifications must come from the edit itself (which cards, fields, layers it touched).
  The spike found them by comparing all cards, which costs ~2 ms per edit at 10,000 cards and grows
  with set size; the production model records touched keys inside the transaction instead.
- Undo history is per session for now; saved version history (snapshots) is a separate feature.

## Production design (Phase 1, step 3)
- `Hammock.Model.Editing.Document` implements this decision. An edit is a `Transaction` on a private copy;
  it records the cards, fields and sets it touched, and the `ChangeSet` it publishes compares only those
  (so adding and removing a card in one edit is no change at all).
- Before an edit is accepted, `ProjectValidator` checks the rules it could have broken: all of them when
  fields, sets or the project name changed, otherwise only the touched cards. Every reachable version is
  therefore valid, and undo can never land on a broken one.
- Edits, undo and redo happen on the thread that created the document; `Current` is readable from any thread.
  Changing the document while it announces a change is refused, so handlers can't start edit loops.
- A randomized test makes 1,500 random edits on 300 cards, checks every change set against the real
  difference, then undoes and redoes everything, comparing each version's full content.
