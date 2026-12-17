# Phase 1 plan — Foundation

> Status: **draft for the project lead's review**, 2026-12-17. Builds on Phase 0 (`spikes/README.md`, ADRs 0001–0009).

## Goal
The first real Hammock: a desktop app that holds a game's card data properly. No card rendering
yet; that is Phase 2. Phase 1 builds the parts everything else stands on:
- the project on disk;
- the schema;
- the card grid;
- import;
- undo;
- snapshots.

**Exit (from the roadmap):** import the lead's existing Google Sheet (as CSV), edit cards, undo anything,
take a snapshot, close the app, reopen, and find everything as it was.

What "done" looks like to the lead, concretely:
1. Create a project and import `VeritasBG_CardList…csv`.
   - The import preview shows the columns mapped to fields, the test row and blank rows offered for skipping,
     and stray spaces trimmed (e.g. the header `" DeckName"`).
   - Near-duplicate choices (`Special`/`special`) are offered for merging.
2. Browse 113 cards in a grid: sort, filter, select many, bulk-edit a field.
3. Edit a card in the detail form, then undo and redo anything (field edits, imports, schema changes),
   with menu labels like "Undo Rename card".
4. Add, rename and reorder fields; turn a text field into a choice field.
5. Take a snapshot ("Imported card list; fixed 4 typos") and see it in the history list.
6. Quit, reopen: same project, same history.
7. Re-import the sheet after editing it in Google Sheets: changed cards update; nothing is duplicated.

## Out of scope for Phase 1
- Card rendering, templates and the canvas (Phase 2).
- Rich text and the text engine (Phase 3). Rules text is a plain multi-line text field for now.
- Print (Phase 4) and node graphs (Phase 5).
- Google Sheets live sync (Phase 6). Phase 1 is CSV only.
- Remote sync and branches (Phase 6). Phase 1 snapshots are local.
- Installers and code signing (Phase 9). The lead runs builds from CI artifacts, as with the benchmark.

## How the work is split
Each step is one pull request: small enough to review, with "what to check" written for a designer.
Production code lives in `src/`, tests in `tests/`. The spikes stay as reference and are never
referenced by production code.

### 1. Solution skeleton
- Projects (one assembly per layer, so a wrong-direction dependency fails to compile):
  - `Hammock.Model` (document model, units);
  - `Hammock.Persistence` (project format);
  - `Hammock.Services` (import/export, versioning);
  - `Hammock.App` (Avalonia).
- Text, Graph, Colour and Evaluation projects are added when their phases start, not as empty shells.
- Test projects (xUnit v3), plus an **architecture test** that fails if a layer references one above it.
- UI strings in resource files from day one (localizable app, vision §5.13).
- CI: build and test on Windows, macOS and Linux.
- **Correction to architecture §2:** the diagram puts Persistence *below* the document model, but
  Persistence reads and writes model types, so it depends on the model. Persistence sits above it.
  (ADR 0010.)

### 2. Units
- A `Length` value type (stored as points in a `double`, created and shown in mm/pt/in). This settles
  open question 4 in architecture §11. Phase 1 needs it for card size per set. (ADR 0011.)

### 3. Document model (production version of the spike)
- Immutable project tree; `Document.Edit(label, …)`; gestures; undo/redo; change notifications.
- **From the spike's findings:** transactions record what they touched (cards, fields, sets), instead of
  comparing the whole project afterwards.
- Undo history is per session and unlimited for now. Saving, closing and reopening keeps the project and
  its snapshots, not the undo history (like Photoshop and Illustrator).
- Tests: property tests (random edits, undo all → identical) ported from the spike and run in CI.

### 4. Project format v1
- A folder per project, as in architecture §8:
  - `project.json`, `schema.json`, `sets/…`, and `cards/<id>.json` (one file per card);
  - stable key order and formatting, so snapshots show clean, readable changes.
- Card IDs: time-ordered unique IDs (as in the spike), shown nowhere in the UI.
- A format version in every file, with a migration framework from day one: a test project in format
  "v0" must open as v1.
- **Saving is atomic:** write to a temporary file, then swap it in. A crash mid-save never corrupts a project.
- **When it saves:** see decision A below.
- Tests:
  - load → save → byte-identical files;
  - a corrupted or newer-version file gives a clear message, never a crash.
- (ADR 0012, project format v1.)

### 5. Schema, sets and cards
- Field types for Phase 1: text, multi-line text, number, choice, multi-choice, yes/no.
  Image fields arrive in Phase 2, with assets.
- **Placeholders like `(x)`** are allowed in number fields as an explicit "to be decided" value. Your sheet
  uses them, and forcing a number would lose information (vision §5.14).
- **Schema changes migrate data, as one undoable step:**
  - renaming a field keeps its data;
  - turning text into choice collects the existing values as choices and offers to merge near-duplicates;
  - deleting a field asks first, and undo brings the data back.
- Sets: create, rename, delete; card size per set; move cards between sets.
- Cards: add, duplicate, delete, bulk edit.

### 6. CSV import and export
- An import preview with:
  - column → field mapping (new fields are created from columns, typed by guessing from the data,
    and the lead can override);
  - rows to skip (blank rows, test rows);
  - whitespace trimming;
  - choice-variant merging.
- **Re-importing updates, it does not duplicate.** Matching (decision B below):
  - by a `Hammock ID` column if the CSV has one (Hammock adds it on export);
  - otherwise by a column the lead picks, defaulting to the card name.

  The preview shows "12 changed, 1 new, 0 removed" before anything is applied.
- The whole import is a single undo step.
- Export: CSV with the `Hammock ID` column, ready to paste back into Google Sheets.
- Tests: fixtures covering quotes, line breaks inside cells, a BOM, leading spaces in headers, and blank rows.
  The lead's real CSV stays in `private/`; tests use invented data.

### 7. App shell, card grid and detail form
- **Main window:**
  - a set list;
  - a card grid (virtualised for large sets): sort, filter, multi-select, inline edit, bulk edit;
  - a card detail form;
  - a schema editor;
  - an undo/redo menu with labels;
  - recent projects.
- Grid control: Avalonia's DataGrid (MIT), unless it proves too limited. TreeDataGrid's current package
  (12.3.4) declares no licence, so it is excluded until that is clear (ADR 0004: permissive licences only).
- Keyboard first: arrow keys, Enter to edit, Ctrl+Z / Ctrl+Y, Ctrl+F for filter.
- The UI layer stays thin: every action is a command in `Hammock.Services`/`Hammock.Model`, tested without the UI.
- **Look and feel:** see decision C below.

### 8. Snapshots and history
- Embedded git through LibGit2Sharp (MIT). The project folder is a git repository; the lead never sees git.
- **Take snapshot:** a suggested message ("Edited 4 cards; added field Cooldown"), editable before saving.
- **History list:** snapshots with date, message and a summary of what changed.
- **Restore a snapshot:** it becomes an ordinary, undoable edit of the current project. History is never
  rewritten, so restoring can't lose work.
- `.hammock/` (caches) is excluded from snapshots.
- **Open question for Phase 2:** git LFS for large art files. libgit2 has no LFS support; ADR 0013 records
  the choice of LibGit2Sharp and this follow-up.

### 9. Phase 1 exit demo
- An end-to-end test on the invented sample CSV: import, edit, undo, snapshot, save, reopen. It runs in
  CI with Avalonia's headless mode.
- The lead runs the same steps on their real CSV with a CI-built app, and judges it.

## Decisions for the lead
These change what gets built. Everything else uses the defaults above.

- **A. When does Hammock save?**
  - **Recommended:** autosave continuously, like Figma or Google Sheets, so there's no Save button and
    no lost work. Snapshots are the deliberate checkpoints.
  - Alternative: classic Save (Ctrl+S), with a "you have unsaved changes" prompt.
- **B. Matching cards on re-import.** Your sheet's `#` restarts in each deck, so it can't identify a card.
  - **Recommended:** match by card name the first time, then by the `Hammock ID` column. Hammock adds
    that column when you export; paste it into your sheet once.
- **C. Look and feel.** Phase 1 is the first real UI.
  - **Recommended:** I build a plain, standard layout first (set list | grid | detail panel, light and dark
    themes following the system), and you redesign it once you can click around.
  - Alternative: you sketch the layout first.
- **D. Is "DeckName" a set, or a field?**
  - In Hammock a *set* is a release or expansion; a *field* describes a card.
  - Recon, Support, Sniper and General look like classes, so the default is a **choice field**, with all
    113 cards in one set.

## Decisions Claude will record as ADRs
- 0010 Layered projects; Persistence above the model (corrects architecture §2).
- 0011 `Length` type: points in a `double`, physical units only.
- 0012 Project format v1 and migrations.
- 0013 LibGit2Sharp for snapshots; LFS deferred to Phase 2.
- 0014 Saving model (after decision A).

## Risks and how they're handled
| Risk | Handling |
|---|---|
| DataGrid too limited for inline editing, bulk edit or large sets | Try it in step 7; fall back to a custom virtualised grid built on the canvas spike's techniques. |
| Schema changes corrupt data | Every schema change is a transaction with migration tests; undo restores the data exactly. |
| Re-import mismatches cards | The preview shows every match before applying; the whole import is undoable. |
| Snapshot repo grows large | Card files are small text; art arrives in Phase 2 with the LFS decision. |
| macOS issues found late | CI builds and tests on macOS from step 1. |
