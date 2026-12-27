# Hammock — Architecture

> Status: draft v0.1, 2026-12-15. Decisions here become Architecture Decision Records (ADRs)
> in `docs/adr/` once confirmed. An ADR is a short file: context → decision → consequences.

## 1. Technology stack

| Concern | Choice | License | Why |
|---|---|---|---|
| Language / runtime | **C# on .NET 10 (LTS)** | MIT | Strong typing catches errors early (important when an AI writes most code and a non-specialist reviews it); first-class Windows; good on macOS; excellent tooling. |
| UI framework | **Avalonia** (current stable) | MIT | Mature cross-platform desktop UI; MVVM; custom-drawn controls for canvas and node editor. |
| 2D rendering (screen, PNG) | **SkiaSharp** | MIT | Chrome/Android's engine; GPU-accelerated; paths, clipping, blend modes, image filters. |
| Text shaping | **HarfBuzzSharp** | MIT | Industry-standard OpenType shaping for every script. |
| Text layout | **Avalonia's text formatter** + Hammock's Text Rules (see §6, ADR 0003) | MIT | HarfBuzz shapes; existing open-source implementations supply Unicode line-breaking and bidi; Hammock writes only the card-specific parts (rules, inline symbols, fitting). |
| Colour management | **LittleCMS 2** (native, via P/Invoke) | MIT | The standard open-source ICC engine: RGB↔CMYK conversion, soft-proofing, rendering intents. |
| Print PDF | **Own PDF/X-4 writer** over our display list (ADR 0007) | — | We need DeviceCMYK vectors, ICC output intents, outlined or embedded fonts, transparency groups, later spot colours/overprint. Few libraries do all of that well; the PDF format itself is well specified. |
| Image import | **SkiaSharp** (PNG, JPEG, WebP), **LibTiff.NET** (TIFF), own readers for Photoshop's flattened picture and SVG (ADR 0022) | MIT / BSD | SVG imports as editable vectors. Magick.NET was rejected: its native library bundles LGPL code. |
| Styling in card data | **Markdig** (CommonMark, inline syntax and paragraphs; ADR 0028) | BSD-2-Clause | The lead types `**bold**` and `*italic*` in the sheet; a real parser follows CommonMark's rules exactly. |
| Versioning | **LibGit2Sharp** (embedded libgit2) | MIT wrapper; libgit2 is GPLv2 with a linking exception, shipped unmodified (ADR 0004 amendment, ADR 0015) | Git without needing git installed or understood. |
| Look: fonts and icons | **IBM Plex Mono**, **Chakra Petch**; **Tabler Icons** (ADR 0016) | SIL OFL 1.1 / MIT | Open fonts built into the app, so it looks the same everywhere; one consistent outline icon set. |
| Installing and updating | **Velopack** (ADR 0024) | MIT | One-click updates from GitHub releases on Windows, macOS and Linux; installers and delta packages. |
| Google Sheets (later) | Google.Apis.Sheets.v4 | Apache-2.0 | Official client. |
| Testing | xUnit + Verify (snapshot tests) + golden-image tests | MIT | See §10. |

All dependencies are permissively licensed (fonts: SIL OFL, ADR 0004 clarification), or (libgit2 only) copyleft with a linking exception and
used unmodified, so the app can later be distributed either open source or commercially (ADR 0004).

## 2. Layered structure

Dependencies point **downward only**. Nothing below the App layer knows the UI exists, so all the
hard logic is testable headlessly (including in CI on Linux).

```
┌──────────────────────────────────────────────────────────────────────┐
│ App (Avalonia)  — windows, panels, view-models, canvas & node-editor   │
│                  controls, input tools. Thin: no business logic.       │
├──────────────────────────────────────────────────────────────────────┤
│ Services        — Import/Export (CSV, Sheets), Versioning (git),        │
│                  Preflight, Search, Analytics, Output jobs              │
├──────────────────────────────────────────────────────────────────────┤
│ Evaluation      — Variant resolution, bindings, node-graph evaluator,   │
│                  Text Rules → produces a DISPLAY LIST per card          │
├──────────────────────┬─────────────────────┬─────────────────────────┤
│ Text engine          │ Graph runtime       │ Color (LittleCMS wrapper) │
├──────────────────────┴─────────────────────┴─────────────────────────┤
│ Persistence     — project folder format, versioned schema, migrations  │
├──────────────────────────────────────────────────────────────────────┤
│ Document model  — immutable project state, transactions, undo/redo     │
└──────────────────────────────────────────────────────────────────────┘
                 Render backends (consume the display list):
          SkiaBackend (screen, PNG, TTS)   PdfBackend (PDF/X-4, CMYK)
```

Each box is a separate .NET project (assembly), so a wrong-direction dependency is a compile error,
not a code-review judgement call; `tests/Hammock.Architecture.Tests` also checks what each layer uses.
Persistence sits above the model because it reads and writes model types (ADR 0010 corrects the first
draft of this diagram). Evaluation needs only the model, not persistence; the Skia backend is the
`Hammock.Rendering` project (ADR 0018). The text engine is `Hammock.Text` (on Model and Evaluation): it lays
text frames out into glyph outlines, so the backends draw text without fonts (ADR 0021). Picture files are read by
`Hammock.Imaging` (on Model and Rendering), which only the App uses (ADR 0022); it writes GIFs too (ADR 0064). The PDF backend is `Hammock.Print`
(on Model, Evaluation and Rendering): it shares the screen's shapes, pictures and laid-out text, so a card prints as it
shows (ADR 0039). Cards for 3D programs are written by `Hammock.Gltf` (on Model and Rendering), with Hammock's own glTF writer (ADR 0063). Colour management is `Hammock.ColourManagement` (on nothing): LittleCMS, built from source, behind
Hammock's own small binding, converting colours and pictures through the user's print profile (ADR 0040). The App drives both to export print
PDFs and to preview sheets (ADR 0042).

## 3. Units and coordinates

- The model stores **physical units** as `Length`: a whole number of EMUs (1 mm = 36,000, 1 pt = 12,700,
  1 in = 914,400), so millimetres, points and inches convert exactly (ADR 0011). **Never pixels.**
- Pixels exist only inside render backends at a chosen DPI.
- Effect parameters (shadow distance, glow radius, stroke width) are physical too, so a 0.5 mm
  glow looks identical at 72 dpi preview and 1200 dpi print.

## 4. Document model and undo

- The whole project state is an **immutable tree** of records (C# `record` types with immutable collections).
  An edit produces a new tree that shares unchanged parts with the old one (cheap).
- All edits go through **transactions**: `doc.Edit("Rename card", tx => …)`. A committed transaction
  pushes the previous root onto the undo stack. Undo = restore the previous root. This makes undo
  *correct by construction* for every feature, including ones not yet written.
- Continuous gestures (dragging, slider scrubbing) coalesce into one undo step.
- Immutable state means the render workers can read a consistent snapshot while the user keeps
  editing — no locks, no half-updated cards.
- Every edit is checked against the project's rules before it is accepted; a refused edit changes nothing.
- The UI observes document changes through `Document.Changed`: each edit records the cards, fields and
  sets it touched, and the published change set lists exactly which of them were added, changed or
  removed, so view-models update only those (ADR 0008).

## 5. Template model: scene tree + bindings + graphs

A template is:
1. **A scene tree** of layers (group, shape, image, text frame, symbol instance, clip group) with
   properties — familiar to Illustrator/Photoshop users and edited directly on the canvas.
2. **Bindings** on any property: a constant (default), a field reference (`card.name`), or a **graph**.
3. **Variant rules**: an ordered list of `condition → template / layer-visibility / property overrides`.
4. **Effect stacks** per layer, which are graphs.

Rendering a card is a pure function:

```
render(project, card, template, outputProfile) → DisplayList
```

- **Resolve variant** → pick template and overrides.
- **Evaluate bindings/graphs** with the card record as input.
- **Lay out text** via the text engine (with Text Rules).
- **Emit a display list**: a flat, resolution-independent list of drawing operations
  (paths with fills/strokes in a defined colour space, glyph runs, images with transforms, clip
  pushes/pops, effect groups).

**The display list is the key seam.** The screen, PNG, PDF and future exporters all consume the same
list, which is how "what you see is what prints" is guaranteed. It is also cacheable per card
(keyed by a hash of its inputs), so a 300-card set re-renders only what changed.

### Node graph runtime
- Typed ports (Text, RichText, Number, Color, Bool, Image, Path, Length, List<T>…); connections
  type-checked in the editor.
- Graphs are pure (no side effects), evaluated lazily with memoization.
- Nodes are defined in code via a small registration API, so the node catalogue grows without
  touching the runtime. (Later: user-defined node groups; possibly a plugin API.)
- Friendly forms (e.g. "Keyword styling" panel) generate and edit standard graphs — one model, two views.

## 6. Text engine (the product's heart)

**We do not write a general-purpose text engine.** We compose one from proven parts and write only
what no library offers. See ADR 0003.

| Part | Source | Effort |
|---|---|---|
| Font loading, glyph outlines | SkiaSharp / FreeType | Use as-is |
| Shaping (ligatures, kerning, complex scripts) | HarfBuzzSharp | Use as-is |
| Unicode line breaking (UAX #14), bidi (UAX #9), script itemizing | Existing permissive implementations (Avalonia's text stack, MIT; or Topten.RichTextKit, Apache-2.0), validated against Unicode's official test files | Reuse / adapt |
| **Text Rules** (keywords, symbols, patterns, self-reference) | Hammock | Ours — no library does this |
| **Line filling into a card text box, inline symbols, shrink-to-fit, overset** | Hammock | Ours — small, because card text is small |

Why this is tractable: card text is a *tiny* subset of typesetting. One rectangular box, a few
paragraphs, no pagination, no text flowing between frames, no vertical text, no hyphenation dictionaries
at first. The hard 80% (shaping, Unicode algorithms) is already solved by others.

Phase 0 evaluated two routes against the same test cards; **Route A was chosen** (ADR 0003, `spikes/README.md`):
- **Route A:** Avalonia's built-in text formatter (WPF-style, supports custom inline runs), with its glyph
  runs converted into Hammock's display list.
- **Route B:** a thin layout layer of our own over HarfBuzz + reused Unicode algorithms.

Route A is less code; Route B gives full control and keeps text independent of the UI framework.
The spike is time-boxed; if neither meets the bar, we stop and rethink rather than sink effort.

Pipeline for one text frame (whichever route):

```
raw field text
  → Text Rules (ordered graph): keyword match → symbol substitution
      → pattern (regex) styles → self-reference → conditional rules
  → Attributed text: runs of {text | inline symbol} with character style
  → Itemize (script, bidi, font fallback) → Shape (HarfBuzz)
  → Line-break and justify → place inline symbols on the baseline
  → Fit loop: shrink size / tracking / leading within allowed ranges
  → Result: positioned glyph runs + inline symbols + OVERSET flag + fit report
```

Requirements:
- Deterministic output on Windows and macOS: fonts load from the project's own font files.
- Glyph outlines available for "convert to outlines" in PDF and for vector effects.
- Golden layout tests for Latin first; Arabic and Japanese before localization ships.

## 7. Colour

- Every colour value stores its colour space: `Rgb(sRGB|AdobeRGB…)`, `Cmyk(profile)`, later `Spot(name, alt)`.
- Images keep their embedded ICC profile.
- **Screen**: everything converted to the display space; optional **soft-proof** through the output
  profile (see how the CMYK print will look, with out-of-gamut warnings).
- **PDF output**: vectors defined in CMYK pass through unchanged (so a 100% K black stays pure black);
  RGB content is converted with the profile's rendering intent; effects (shadows, glows, bevels)
  are rasterized at output DPI in the working space, then converted. Output intent embedded (PDF/X-4).

## 7a. Special finishes and 3D preview

- **Finishes** (foil, gloss, height) come from the same steps as the colours: each `DrawOp` says what it brings
  (`StepFinish`), and Rendering draws one as a picture in grey, white being more (ADR 0062). Screens show them as a sheen; print and
  plain exports leave them out.
- **For 3D** (ADR 0063) `CardMaps` turns a side of a card into a material: colour, metal, roughness, height and normals. `GlbFile` writes
  the card as an object with it.
- **The 3D window** (ADR 0064) draws the card from the same maps, with one Skia shader (`Hammock.Rendering/Space`) and no 3D engine: on the graphics card, or
  on the processor in the same picture. The App holds how it moves (`CardMotion`) and saves pictures of it; `Hammock.Imaging` writes its GIFs.
- *Later:* the PDF backend writes each finish as a named spot-colour separation (overprinting), as print shops expect
  ([finishes plan](plans/finishes.md)).

## 8. Project format on disk

A project is a folder (and a git repository). Everything is human-readable JSON with a format version.

```
MyGame/
  project.json            # format version (4), name, sets in order, colour swatches
  schema.json             # field definitions
  cards/
    01HX…QZ.json          # one file per card, named by stable ID → clean git diffs
  templates/
    01HX…7K.json          # one file per template (ADR 0017)
  rules/
    text-rules.json       # keyword glossary, symbol rules, pattern rules
  styles/styles.json
  symbols/                # symbol definitions + their SVG/PNG
  assets/                 # art, frames, textures (git LFS for large files)
  fonts/                  # the project's own font files, copied in (ADR 0021)
  output-profiles/
  .hammock/            # caches; git-ignored
```

- A loader per format version + explicit migrations; old projects always open.
- JSON is written with stable key order and formatting so diffs are minimal.
- Saves are incremental and atomic (journalled); the details are in ADR 0012. Saving is automatic (ADR 0013).

## 9. Versioning, explained for a git newcomer

- **Git** keeps every saved state of the project folder. The app embeds it; you never type git commands.
- **Snapshot** = a commit. The app suggests a message ("Edited 4 cards, changed Creature template").
- **Playtest build** = a tag on a snapshot + the exported PDFs stored alongside.
- **Card history** = the app reads git history for one card file and shows rendered before/after.
- **Collaboration later**: push/pull to a remote (e.g. a private GitHub repo). One file per card means
  two people editing different cards never conflict; same-card conflicts are resolved field by field in the app.
- **Large binaries** (PSDs, high-res art) go in Git LFS so the repository stays fast.

## 10. Quality and engineering practice

Because Claude Code writes the code and the lead reviews behaviour more than code, guardrails are automated:

- `Nullable` enabled, analyzers on, **warnings are errors**. Consistent style enforced by `.editorconfig`.
- **Tests**:
  - Unit tests for model, transactions, rules, graph nodes.
  - **Golden-image tests**: reference cards rendered to PNG and compared to approved images.
    Changes produce a visual diff for the lead to approve or reject — reviewable by a designer.
  - PDF tests: structural checks (colour spaces, output intent, fonts) + rasterized comparison.
  - Round-trip tests: load → save → identical files.
  - Property tests for undo: random edit sequences, undo all → original state.
- **CI** (GitHub Actions): build + all tests on Windows and macOS for every pull request.
- **Workflow**: small branches and pull requests, each with a description of what to check visually.
  `main` is protected; nothing merges with red CI.
- **CLAUDE.md** in the repo records conventions, so every Claude session works the same way.
- **ADRs** for every significant decision, so the "why" survives.

## 11. Open questions / decisions pending

1. Licence for Hammock's own code (free + donations decided; open-source or not is still open — ADR 0004).
2. Text route A vs B — settle in Phase 0 spike (ADR 0003).
3. Source of truth when Google Sheets sync exists: proposal is the app is the source of truth, Sheets is a synced view.
4. ~~Length representation (§3)~~ — settled: whole EMUs (ADR 0011).
5. Redistributable CMYK ICC profiles to ship with Hammock (ADR 0007).
