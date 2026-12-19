# 0013. Autosave; snapshots are the deliberate checkpoints

- **Status:** Accepted (decision A by the lead, 2026-12-17)
- **Date:** 2026-12-19

## Context
Designers expect never to lose work. With git snapshots coming (step 8), "Save" as a manual action would
mean two overlapping ideas of keeping work: saving and snapshotting.

## Decision
- The project saves itself: one second after editing pauses, and at least every ten seconds while it
  doesn't. There is no Save command. Snapshots (git commits) are the deliberate checkpoints you name and
  return to. Undo history lasts for the session.
- `Hammock.Services.Autosaver` listens to `Document.Changed` and saves `Document.Current` in the
  background, one save at a time. Because each version is immutable (ADR 0008), saving never blocks editing
  and always writes one complete, valid version.
- Undoing back to the saved version writes nothing. Closing the project flushes: it waits for the last save.
- A failed save (disk full, folder deleted, permissions) keeps every change in memory, reports
  `SaveState.Failed` and `SaveFailed`, and retries at the next change. A project folder that has disappeared
  is never recreated in part.

## Consequences
- The UI shows the save state (step 7) and must make a failure impossible to miss.
- Time is injected (`TimeProvider`), so tests check the timing without waiting.
