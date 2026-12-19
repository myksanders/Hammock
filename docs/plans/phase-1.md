# Phase 1 plan — Foundation

> Status: **agreed**, 2026-12-17; decisions A–D below were made by the project lead. Builds on Phase 0 (`spikes/README.md`, ADRs 0001–0009).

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

### 1. Solution skeleton ✅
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

### 2. Units ✅
- A `Length` value type, stored as whole EMUs so mm, pt and in convert exactly; created and shown in mm/cm/pt/pc/in.
  This settles open question 4 in architecture §11. Phase 1 needs it for card size per set. (ADR 0011.)

### 3. Document model (production version of the spike) ✅
- Immutable project tree; `Document.Edit(label, …)`; gestures; undo/redo; change notifications.
- Built in `src/Hammock.Model` (types) and `src/Hammock.Model/Editing` (document, transactions, rules).
  Every edit is checked against the project's rules before it is accepted (`ProjectValidator`); a refused
  or failed edit changes nothing. Edits are made on the thread that opened the document; any thread may read.
- **From the spike's findings:** transactions record what they touched (cards, fields, sets), instead of
  comparing the whole project afterwards.
- Undo history is per session and unlimited for now. Saving, closing and reopening keeps the project and
  its snapshots, not the undo history (like Photoshop and Illustrator).
- Tests: property tests (random edits, undo all → identical) ported from the spike and run in CI.

### 4. Project format v1 ✅
- Built in `src/Hammock.Persistence` (`ProjectFolder`, `ProjectReader`, `ProjectWriter`, `AtomicCommit`) and
  `src/Hammock.Services/Autosaver.cs`. Sets live in `project.json` rather than a `sets/` folder (ADR 0012).
- A folder per project, as in architecture §8:
  - `project.json`, `schema.json`, `sets/…`, and `cards/<id>.json` (one file per card);
  - stable key order and formatting, so snapshots show clean, readable changes.
- Card IDs: time-ordered unique IDs (as in the spike), shown nowhere in the UI.
- A format version in every file, with a migration framework from day one: a test project in format
  "v0" must open as v1.
- **Saving is atomic:** write to a temporary file, then swap it in. A crash mid-save never corrupts a project.
- **When it saves:** autosave, a moment after each change (decision A).
- Tests:
  - load → save → byte-identical files;
  - a corrupted or newer-version file gives a clear message, never a crash.
- (ADR 0012, project format v1; ADR 0013, autosave.)

### 5. Schema, sets and cards ✅
- Built as `Hammock.Model.Conversion` (`FieldTypeChange`: a preview of what happens to every card, and
  look-alike choice spellings to merge) and `Hammock.Services.Editing.ProjectCommands` (every structural edit,
  one labelled undo step each). Undo labels are keys (`EditLabels`), shown translated from `Strings.resx`;
  a test checks every key has a text. The confirmation dialogs arrive with the screens in step 7.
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

### 6. CSV import and export ✅
- Built as `Hammock.Persistence.Csv` (reading and writing) and `Hammock.Services.Csv` (`ImportPlan`, `TypeGuess`,
  `CsvExport`); ADR 0014. Checked privately against the lead's sheet; the preview screen arrives in step 7.
- An import preview with:
  - column → field mapping (new fields are created from columns, typed by guessing from the data,
    and the lead can override);
  - rows to skip (blank rows, test rows);
  - whitespace trimming;
  - choice-variant merging.
- **Re-importing updates, it does not duplicate.** Matching (decision B):
  - by a `Hammock ID` column if the CSV has one (Hammock adds it on export);
  - otherwise by a column the lead picks, defaulting to the card name.

  The preview shows "12 changed, 1 new, 0 removed" before anything is applied.
- The whole import is a single undo step.
- Export: CSV with the `Hammock ID` column, ready to paste back into Google Sheets.
- Tests: fixtures covering quotes, line breaks inside cells, a BOM, leading spaces in headers, and blank rows.
  The lead's real CSV stays in `private/`; tests use invented data.

### 7. App shell, card grid and detail form ✅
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
- **Look and feel:** a plain standard layout first, for the lead to redesign (decision C).
  - Reference for the redesign: the lead loves the style of DATABOi, an app by their friend Andreas
    (installed on the lead's Windows PC). Borrow its feel (layout, spacing, colours, type), not its files,
    unless Andreas agrees.
- *As built:* `ProjectSession` (services) ties a project folder to its document, commands and autosaver.
  The App reaches CSV files and load errors only through services types (`CsvSheet`,
  `ProjectOpenException`), as ADR 0010 requires. View models are tested with scripted dialogs
  (`FakeDialogs`); `Hammock <folder>` on the command line opens that project.

### 8. Snapshots and history ✅
- Embedded git through LibGit2Sharp (MIT wrapper; libgit2 itself is GPLv2 with a linking exception, allowed
  by the ADR 0004 amendment the lead approved). The project folder is a git repository; the lead never sees git.
- **Take snapshot:** a suggested message ("Edited 4 cards; added field Cooldown"), editable before saving.
- **History list:** snapshots with date, message and a summary of what changed.
- **Restore a snapshot:** it becomes an ordinary, undoable edit of the current project. History is never
  rewritten, so restoring can't lose work.
- `.hammock/` (caches) is excluded from snapshots.
- **Open question for Phase 2:** git LFS for large art files. libgit2 has no LFS support; ADR 0015 records
  the choice of LibGit2Sharp and this follow-up.
- *As built (ADR 0015):*
  - Snapshots are built from the project in memory.
  - Before restoring, any unsnapshotted work is kept in a snapshot first, so restoring can't lose work
    even after the undo history is gone.
  - A snapshot with nothing new isn't taken.
  - Under a second at 10,000 cards.

### 9. Phase 1 exit demo
- An end-to-end test on the invented sample CSV: import, edit, undo, snapshot, save, reopen. It runs in
  CI with Avalonia's headless mode.
- The lead runs the same steps on their real CSV with a CI-built app, and judges it.
- *As built:* the automated demo is `tests/Hammock.App.Tests/ExitDemoTests.cs`. It covers the seven points
  under "What done looks like" on an invented sheet with the real sheet's quirks (`TestData/`), through the
  app's own view models and a headless window. It found that a repeated list ("Fast, Guard" on two cards)
  was guessed as one choice; lists are now checked first. **The lead's own run is still to come.**

## Decisions by the lead (2026-12-17)
- **A. Saving: autosave.** Every change is saved within moments; there is no Save button. Snapshots are
  the deliberate checkpoints. Undo history lasts for the session.
- **B. Re-import matching:** by card name the first time, then by the `Hammock ID` column. Hammock's CSV
  export adds that column, to be pasted into the sheet once.
- **C. Layout:** Claude builds a plain standard layout first (set list | card grid | detail panel, light and
  dark themes following the system); the lead redesigns it once it can be used.
- **D. DeckName is a choice field.** All 113 cards sit in one set.

## Decisions Claude will record as ADRs
- 0010 Layered projects; Persistence above the model (corrects architecture §2).
- 0011 `Length` type: whole EMUs, physical units only.
- 0012 Project format v1 and migrations.
- 0013 Autosave; snapshots as the deliberate checkpoints (decision A).
- 0014 CSV import and export.
- 0015 LibGit2Sharp for snapshots; LFS deferred to Phase 2.

## Risks and how they're handled
| Risk | Handling |
|---|---|
| DataGrid too limited for inline editing, bulk edit or large sets | Try it in step 7; fall back to a custom virtualised grid built on the canvas spike's techniques. |
| Schema changes corrupt data | Every schema change is a transaction with migration tests; undo restores the data exactly. |
| Re-import mismatches cards | The preview shows every match before applying; the whole import is undoable. |
| Snapshot repo grows large | Card files are small text; art arrives in Phase 2 with the LFS decision. |
| macOS issues found late | CI builds and tests on macOS from step 1. |
