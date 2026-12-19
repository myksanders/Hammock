# 0015. Snapshots are git commits, made with LibGit2Sharp; LFS deferred

- **Status:** Accepted (licence exception approved by the lead, 2026-12-19)
- **Date:** 2026-12-19

## Context
Decision A makes snapshots the deliberate checkpoints: named versions the lead can look back at and go back
to. The lead must never need to know git, or have it installed. Git is still the right store: it is
compact, it's an industry standard, and it keeps open a later option to sync projects to GitHub or share them.

LibGit2Sharp (MIT) wraps libgit2, which is licensed **GPLv2 with a linking exception**. That is not one of
the permissive licences ADR 0004 allows. The exception lets programs link libgit2 and be distributed
"without any restriction coming from the use of this file". The GPL still covers changes to libgit2
itself, and distributing libgit2 on its own.

## Decision
- **Library:** LibGit2Sharp 0.32.0 in the Services layer. ADR 0004 is amended to allow libraries under a
  copyleft licence with a linking exception, used **unmodified**. The lead approved this on 2026-12-19.
  The architecture tests confine the package to Services.
- **Licence text:** libgit2's licence ships with the app in `licenses/libgit2.txt`. A full third-party
  notices file is a release task.
- **One commit per snapshot** on branch `main` of a repository in the project folder, created on the
  first snapshot.
  - A snapshot is built from the `Project` in memory (the same bytes the format writes), not from the
    files on disk. It records exactly the version the lead saw, even while an autosave is writing.
  - Git's index is then updated so the folder looks clean to anyone who does use git tools.
  - `.hammock/` is never in a snapshot.
- **Nothing new, no snapshot.** If the project equals the latest snapshot, none is taken, and the app
  says why.
- **Author:** the computer's user name. Git requires an email, and Hammock never asks for or guesses a
  real one, so snapshots use `snapshots@hammock.invalid` (a reserved domain that can't belong to anyone).
- **Restoring:**
  - It is one ordinary, undoable edit that replaces the whole project (`Transaction.ReplaceProject`).
    History is never rewritten.
  - If the project changed since the latest snapshot, that state is snapshotted first, so restoring can't
    lose work even after the session's undo history is gone.
  - Older snapshots go through the format migrations, as opening a folder does.
- **Suggested messages:** "Edited 2 cards; added field Cooldown". Services compares the latest snapshot
  with the current project (`ChangeSummary`); the app words it in the lead's language.
- **Threads:** snapshot work runs off the UI thread. At 10,000 cards, a snapshot, a summary or a restore
  each take under a second. Git's errors become `SnapshotException`, so the app never depends on git
  types (ADR 0010).

## Consequences
- **Large art files:** libgit2 has no Git LFS support. Art arrives in Phase 2, which must choose how to
  version large files: LFS through another route, keeping art outside snapshots, or content-addressed
  storage of our own.
- **Changes to libgit2 itself:** these would fall under the GPL, so we don't make them. A bug in libgit2
  is fixed upstream, or worked around in our code.
- **A git repository in the project folder:** the project can later be pushed to GitHub with ordinary
  tools, without conversion.
