# Hammock — Product Vision & Spec

> Status: draft v0.2, 2026-12-15. Owner: project lead (graphic designer).
> Engineering is done by Claude Code under the guardrails in `architecture.md`.

## 1. What this is

**Hammock** is free software (supported by donations) for card game makers. Its ambition is narrow and
deep: do *one* niche — designing and producing sets of rectangular cards — better than any other tool.
Clean UI and UX are a feature, not a finishing touch.


A desktop application (Windows first, macOS second) for **designing, laying out, managing and
printing whole sets of cards** for any tabletop card game. It combines four tools that card
designers juggle today:

| Today they use… | For… | Hammock equivalent |
|---|---|---|
| Google Sheets / Excel | Card data | **Set view**: typed card database with grid + on-card editing |
| Illustrator / Photoshop | Frames, icons, art placement | **Template editor**: vector/raster canvas with layers |
| InDesign Data Merge + GREP styles | Merging data into layouts, styling rules text | **Bindings + Text Rules** |
| Acrobat preflight + printer emails | Print-ready output | **Output profiles + Preflight** |

## 2. Guiding principles

1. **Game-agnostic.** No built-in notion of "mana", "rarity" or "creature". Every game defines its
   own schema. Magic-scale depth is the benchmark, not the model.
2. **Never leave the app.** Fixing a typo, nudging overset text, swapping art or tweaking a frame
   all happen in place. Data and layout are separate *concepts* but are edited side by side.
3. **Everything is undoable.** Every change, in every editor, goes through one undo history.
4. **Print-correct by construction.** Physical units (mm/pt), never pixels, in the model. Colour is
   managed end to end. Effects render at output resolution. What prints is what you saw (soft-proofed).
5. **Hard things first.** The risky foundations (text engine, colour-managed PDF, document model)
   are built and proven before features pile on top of them.
6. **Readable, durable project files.** Text-based, documented, versioned format. Your work is never
   locked inside the app.

## 3. Users and roles

Initially one user (the designer-developer); eventually distributed to card game makers.
The app should eventually offer focused workspaces per role over the same project:

- **Game designer** — schema, card data, rules text, keywords, set balance, playtest builds.
- **Artist / graphic designer** — templates, frames, symbols, art placement, art status.
- **Production / printer** — output profiles, preflight, imposition, colour, final PDFs.

## 4. Core concepts (glossary)

| Concept | Meaning |
|---|---|
| **Project** | One game. A folder on disk (and a git repository). |
| **Schema** | The game's card fields, defined by the designer: name, type, cost, rules text, art, etc. Each field has a type (text, rich text, number, choice, multi-choice, image, boolean, list). |
| **Set** | A named group of cards within a project (a release, expansion, starter deck…). |
| **Card** | One record conforming to the schema. Has a stable ID that never changes, even when renamed. |
| **Template** | A layout that renders a card. Built from layers on a canvas, plus bindings and node graphs. |
| **Variant rule** | Chooses which template / which layers apply to a card, by data (e.g. `type = Spell` → Spell frame; `faction = Fire` → red border). |
| **Binding** | A connection from card data to a layer property (text content, image, visibility, colour…). |
| **Text Rules** | Ordered rules applied to text: style keywords, substitute symbols, apply reminder text, etc. The heart of the app. |
| **Symbol library** | Named inline graphics (vector or raster) used in text: `{R}` → red mana icon. |
| **Styles** | Paragraph and character styles (InDesign-like), shared across templates. |
| **Asset** | Any image, vector, or font file the project uses. |
| **Output profile** | A target: card size, bleed, safe zone, resolution, colour profile, sheet layout, marks. |
| **Snapshot** | A saved point in history (git commit, wrapped in friendly UI). |
| **Playtest build** | A named, tagged snapshot plus its exported output ("Playtest 4"). |

## 5. Feature areas

Each area lists **MVP** (needed for the first genuinely useful version) and **Later**.

### 5.1 Project & schema
- MVP: create project; define fields and types; reorder/rename fields safely (renames migrate data);
  multiple sets per project; card size per template.
- Later: schema migrations with preview; field "roles" (hints like *cost*, *category*) used by analytics;
  computed fields (e.g. total cost from symbols).

### 5.2 Card data editing
- MVP: spreadsheet-style grid of cards (sort, filter, multi-select, bulk edit); card detail form;
  **click text on the rendered card to edit it in place**; live preview of every change.
- Later: side-by-side compare of two cards; card comments/notes.

### 5.3 Template editor (canvas)
Illustrator/Photoshop-familiar tools:
- MVP: layers and groups; rectangles/ellipses/paths (pen tool); fill, stroke (width, join, cap, dash);
  clipping masks; place PNG/JPG/TIFF/SVG; place PSD (as flattened image, or individual layers as images);
  text frames; guides for trim/bleed/safe; snapping; alignment.
- MVP: bindings (layer property ← card field) and variant rules.
- Later: boolean path ops; gradients/mesh; layer effects on vectors; components (reusable groups);
  double-sided cards and card backs.
- Out of scope until the core is excellent: non-rectangular cards. Standard rectangular sizes
  (poker, bridge, tarot, mini, etc.) plus custom rectangular sizes only.

### 5.4 Node graphs (the "geometry nodes" idea)
The canvas is where you *place* things; node graphs are where you define *logic and processing*.
Think Blender: objects live in the viewport, and node graphs/modifiers hang off them.

Node graphs appear in three places:
1. **Text Rules graphs** — how a field's raw text becomes styled, symbol-rich text.
2. **Property graphs** — compute a layer property from data (e.g. frame colour from faction, with fallbacks).
3. **Effect graphs** — non-destructive effect chains on a layer: shadow → glow → bevel → colour adjust,
   each with its own tweakable parameters.

Simple cases never require opening a graph: common rules get friendly forms ("Make these keywords bold"),
which *are* graphs underneath and can be opened and extended. One model, two views.

### 5.5 Text engine and Text Rules (highest priority feature)
- Any font (OpenType/TrueType, variable fonts); proper shaping for any script; bidi; language-aware line breaking.
- Paragraph/character styles; rich text with inline symbols aligned to baseline or centred on x-height.
- Text Rules (ordered, per template or project-wide), e.g.:
  - *Keyword styling*: for each keyword in the glossary → bold; optionally add italic reminder text after the first use.
  - *Symbol substitution*: `{R}` → symbol "Red" from the library, scaled to text size.
  - *Pattern rules*: regex-based (like InDesign GREP styles) for power users; e.g. text in parentheses → italic.
  - *Self-reference*: `~` or `CARDNAME` → the card's current name.
  - *Conditional*: rules that apply only when a field matches (only on Spells, only in the flavour field…).
- Fitting: shrink-to-fit with min size; tracking/leading adjustment; vertical alignment; per-card manual overrides.
- **Overset detection** everywhere: flagged in the grid, the canvas, and preflight.

### 5.6 Assets & art
- MVP: asset library; place, crop, pan, scale art within a frame; effective-resolution readout (ppi at print size).
- Later: art status (placeholder → commissioned → in review → final), artist credit field, relink/replace across cards.

### 5.7 Search & query
- MVP: full-text search over all fields; filters by any field; saved searches ("all Fire creatures with cost ≥ 4").
- Later: rules-text find & replace across the set with preview; keyword usage report ("which cards use *Haste*?").

### 5.8 Set analytics (game-agnostic)
Because the schema is typed, analytics are generic: there's no hard-coded "rarity" or "mana curve".
- **Distribution** of any choice field (rarity, faction, type) — bar/pie.
- **Histogram** of any number field (cost, power) — e.g. a "curve".
- **Cross-tab** of two fields (faction × cost).
- **Keyword/term frequency** in rules text.
- **Targets**: declare the intended distribution ("60 commons, 40 uncommons, 6 per faction per cost")
  and see where the set deviates — the designer's "set skeleton".

### 5.9 Versioning & collaboration
- MVP: embedded git (no command line ever needed). Snapshots with a message; history of the whole project
  and of a single card, with **visual before/after diff** of the rendered card and field-level diff.
- MVP: playtest builds (tag + exported PDFs).
- Later: sync with a remote (GitHub etc.); branches for experiments ("try a new frame"); merge with
  conflict resolution per field; role-based workspaces.

### 5.10 Output
- MVP: **print PDF** — PDF/X-4 (native) and PDF/X-1a (transparency flattened, for printers that require it), CMYK via ICC profile, text as live fonts or outlines (choice),
  bleed, crop marks, single-card or imposed sheets (n-up with gutters), any card size.
- MVP: PNG per card at any DPI.
- Later: Tabletop Simulator deck sheets; print-and-play presets (Letter/A4 home printing); printer presets library.

### 5.10a Special finishes and 3D preview
Special finishes are first-class, not an afterthought:
- **Finish layers** in templates: foil, spot UV / gloss varnish, white ink, emboss/deboss height.
  Each is a mask (vector or raster) that can be bound to data like any other layer
  ("foil the name bar on rare cards").
- **Print output**: each finish exported as a separate spot-colour plate / separation, as print shops require.
- **3D finish preview** (later, ambitious): a real-time, physically-based view of the card that you can tilt
  under studio lighting — foil sparkle, varnish gloss, emboss relief — rendered from the same finish layers.
  The project lead has professional experience with this, so it is a deliberate long-term goal.

### 5.11 Preflight
One "Problems" panel for the whole set: overset text, missing assets, missing fonts, low-resolution
art at print size, content outside safe zone, out-of-gamut colours, unused symbols, broken bindings.

### 5.12 Import / export
- MVP: CSV import with column→field mapping (re-runnable, updates by card ID); CSV export.
- Later: Google Sheets two-way sync with an explicit review-changes step (no silent overwrites).

### 5.13 Localization
- The app UI is localizable from day one (all strings in resource tables).
- Card data: fields can be marked *translatable*; each card then stores one value per language,
  and output can be generated per language. Templates must cope with longer text (fitting, preflight).

## 5.14 Lessons from real card data
Profiling a real 113-card set shaped these requirements:
- **Card cross-references**: cards name other cards in quotes. Hammock links them, flags broken ones
  (case and punctuation differences included) and updates them when a card is renamed.
- **Design placeholders**: values such as `(x)` are written many inconsistent ways. Hammock recognises them,
  highlights them while designing, and preflight counts the ones still unresolved.
- **Typed fields prevent drift**: free-text columns accumulate variants (`Special`/`special`, `Modifier`/`Modfier`).
  Choice fields stop this; CSV import offers to merge variants.
- **Import preview**: real sheets contain test rows, blank separator rows and stray whitespace; import lets
  the designer choose rows to skip and trims automatically.
- **Flavour + attribution** is a common two-field pattern that a template lays out as one block.

## 6. Explicit non-goals (for now)
- Raster painting/retouching (that stays in Photoshop/Krita).
- Full illustration tooling to replace Illustrator for artwork creation.
- Real-time multi-user editing.
- Simulating game rules / digital playtesting engine.

## 7. Decisions so far
- Name: **Hammock**.
- Distribution: free, donation-supported. Licence for Hammock's own code: to be decided (see ADR 0004).
- Card shapes: rectangular, standard and custom sizes. Other shapes only after the core is excellent.
- Double-sided cards and backs: eventually, not in MVP.
- Special finishes: yes, including a 3D preview as a long-term goal.

## 8. Open questions
See `architecture.md` §11.
