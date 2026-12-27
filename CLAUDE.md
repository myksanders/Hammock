# Working on Hammock

Read `docs/vision.md`, `docs/architecture.md`, `docs/roadmap.md` and the ADRs in `docs/adr/` before
making design decisions.

## Principles
- Build it right, not fast: no shortcuts taken only because they are convenient.
- Respect the layering in `docs/architecture.md` §2: dependencies point downward; no logic in the UI layer.
- Every document change goes through a transaction so it is undoable.
- Physical units in the model, never pixels.
- Only permissively licensed dependencies (ADR 0004).
- Significant decisions get an ADR.

## Repository layout
- `src/` — production code, one project per layer (ADR 0010): `Hammock.Model` ← `Hammock.Persistence`
  ← `Hammock.Services` ← `Hammock.App`, with `Hammock.Evaluation`, `Hammock.Rendering` (ADR 0018) and
  `Hammock.Text` (ADR 0021) beside Persistence, and `Hammock.Imaging` (picture files, ADR 0022) and `Hammock.Gltf` (cards as 3D
  objects, ADR 0063) above Rendering for the App. `tests/Hammock.Architecture.Tests` enforces the direction.
- `tests/` — one test project per production project that has code worth testing, plus architecture tests.
- `spikes/` — Phase 0 experiments. Reference only: production code never references them.
- `layouts/` — the starting layouts that ship with Hammock, as a project and packed (ADR 0056; `layouts/README.md` says how to change one)
- `recipe-cards/` — the deck with a card for every ready-made effect, made by `tools/recipe-cards` and never by hand (ADR 0060): a new
  effect needs its card, and a changed one a new run of the tool
- `docs/` — vision, architecture, roadmap, ADRs, phase plans (`docs/plans/`), and the user guide
  (`docs/guide/`): when a change alters what the lead sees or does, update the guide in the same branch, with a line in
  `whats-new.md`. Help shows these pages in the app (ADR 0053): a new page goes in the table in `docs/guide/README.md`,
  and a new panel or window gets a `c:Help.Topic`.

## Building and testing
```bash
dotnet build Hammock.slnx -c Release
dotnet test --solution Hammock.slnx -c Release --no-build
```
Tests use xUnit v3 on Microsoft.Testing.Platform (`global.json`); UI tests run headless (`[AvaloniaFact]`).
Set `AVALONIA_TELEMETRY_OPTOUT=1` and `TESTINGPLATFORM_TELEMETRY_OPTOUT=1` where the network blocks telemetry.

## Conventions
- User-visible text goes in `src/Hammock.App/Resources/Strings.resx`, never in `.axaml` or `.cs` (a test checks).
  Lower layers hold keys, not text: undo labels are `EditLabels` keys shown via `Edit_<key>` resources.
- Test names read as sentences: `Undo_restores_the_previous_version`.
- A document or project session belongs to one thread (the UI thread). Tests that `await` while using one
  run inside `UiThread.Run` (`tests/Shared`) or as `[AvaloniaFact]`; otherwise they pass or fail by timing.
- The look lives in `src/Hammock.App/Theme/` (ADR 0016). Views use palette keys (`Hammock.*`), never colour
  values; panels are `HammockPanel`s; icons are `Icon`s with keys from `Theme/Icons.axaml`, which
  `tools/make-icons.py` generates (add an icon there, never by hand).
- Drawing changes are checked by golden images (ADR 0018). A failing one leaves pictures in
  `artifacts/golden/`; look at them before approving with `HAMMOCK_APPROVE_GOLDEN=1`, and show the lead any
  change in look. Reference art is drawn in code, never taken from the lead's files.
- Licences that must ship with the app live in `licenses/` and are copied next to it.
- Changing what a project file holds means a new format number, a migration and new golden files
  (ADR 0012, `tests/Hammock.Persistence.Tests/GoldenWriter.cs`). Folders with one file per item are listed
  in `ProjectFormat.ItemFolders`; never hard-code `cards/`.
- Work moves step by step on a branch; Claude opens and merges pull requests at natural milestones (not
  every step), once CI passes on every platform. Each description says what changed and what the lead can
  check or try.
- After merging a milestone, Claude drafts release notes in plain language (what's new, what to try) and the
  lead publishes the GitHub release (`v0.N.0`, decision L) with them: Claude's sessions may not create
  releases. Publishing starts `.github/workflows/release.yml`, which attaches the installers and update
  packages for every system; installed copies update themselves from them (ADR 0024).
- The lead does not review code: tests, analyzers and the architecture tests are the review. Claude works
  on until a decision is genuinely the lead's (product behaviour, look and feel, priorities, anything
  hard to reverse), and asks then.

## The project lead
A graphic designer (Adobe, 2D/3D/motion) with some IT, Python, bash and SQL background, new to git.
Explain changes in plain language, and say what to check visually.

## Data
Real card data (CSV exports of the lead's Google Sheet) is private and must never be committed.
Keep it in `private/`, which is git-ignored.
