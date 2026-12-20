# Phase 2 plan — Templates and rendering

> Status: **agreed**, 2026-12-19; decisions E–H below were made by the project lead. Builds on Phase 1
> (`docs/plans/phase-1.md`) and the Phase 0 spikes (ADRs 0003, 0006, 0007, 0009).

## Goal
Hammock draws cards. Phase 2 adds:
- **templates:** card layouts built from layers on a canvas;
- **bindings:** a layer shows a card's data, e.g. its name or its art;
- **variant rules:** a card's data picks its frame or layers, e.g. Attack cards get the red frame;
- **rendering:** every card in a set drawn from its template, on screen and as PNG.

**Exit (from the roadmap):** one real card type of the lead's game, rebuilt fully in Hammock and rendered
for the whole set.

What "done" looks like to the lead, concretely:
1. Create a template at the set's card size. Trim, bleed and safe-area guides show on the canvas.
2. Design the frame in Hammock (decision F):
   - shapes and pen paths with fill (flat or gradient) and stroke, groups, clipping;
   - supporting graphics (icons, cost symbols) placed as PNG or SVG, with SVG as editable vectors;
   - a layers panel to reorder, hide, lock and rename.
3. Link the card art (decision E):
   - pick the art folder once, and each card finds `{CardArt}.png` in it;
   - link any card by hand where that fails or for an exception;
   - the art fills an art frame and can be panned and scaled;
   - the effective resolution (ppi at print size) shows, with a warning when it is too low for print;
   - missing art is listed, never silently blank.
4. Bind the layers to fields: the name, cost and type text, the art, a colour or a layer's visibility.
   Switch between cards to check the template with real data.
5. Add variant rules, e.g. `Type = Attack` → red frame, `Target is empty` → hide the target icon.
6. See every card of the set rendered as thumbnails, updating as you edit. Export the set as PNGs.
7. Undo anything, snapshot, quit, reopen: the same templates and cards. Restoring an old snapshot
   whose art has since moved says which art it can't find.

## Out of scope for Phase 2
- The production text engine (Phase 3): Text Rules, keyword styling, inline symbols, mixed styles within
  a frame, a keyword glossary. Phase 2 has plain text frames (decision G).
- Print PDF, CMYK colour management, soft proof and imposition (Phase 4).
  - CMYK colours can already be chosen and are stored exactly.
  - Until Phase 4 they show on screen through a simple, uncalibrated conversion, labelled as such.
- Node graphs and effect stacks such as shadow and glow (Phase 5). Bindings are constant or field only.
- Double-sided cards and card backs (later, per the vision).
- PSD layers as separate images. A PSD places as its flattened image; layers can follow if needed.
- Art status tracking and relink across cards (Phase 6).

## New parts of the architecture
- **Two new layers** (ADR 0010 gets an amendment):
  - `Hammock.Evaluation`: resolve variants, evaluate bindings, lay out text, produce the display list.
    Pure: no files, no UI.
  - `Hammock.Rendering`: the Skia backend that draws display lists to images. Phase 4 adds the PDF backend
    beside it.
- **Text:** Route A (ADR 0003) uses Avalonia's text formatter. Text layout therefore sits behind a
  Hammock interface in its own project, the only one below the App allowed to use Avalonia's text types.
  Golden images lock its output.
- **Project format v2:** adds `templates/`, `assets/` (frame pieces and supporting graphics), `fonts/`
  and the card-art links.
  - The first real migration (v1 → v2) runs with the existing backup and upgrade path.
  - Format v1's golden files stay, so old projects keep opening.
- **Colour values** carry their colour space from the start (architecture §7), so nothing is converted
  until output.

## How the work is split
Each step is tested on its own. Pull requests at natural milestones, as in Phase 1.

### 0. Look and feel (needs the lead) ✅ approved by the lead, 2026-12-19
Restyle the Phase 1 screens toward the reference the lead likes (DATABOi, by Andreas), before Phase 2
adds many new panels. That way the canvas, the layers panel and the properties panel are built in the
right style once, not restyled later. Needs screenshots from the lead, or the lead's PC connected.
Hammock borrows the feel (layout, spacing, colour, type), not files. Can move later if the lead prefers.

Built from the lead's screenshot (ADR 0016): dark palette with a lime accent, IBM Plex Mono and Chakra
Petch, Tabler icons, cut-corner panels with title tabs, and a top bar with the menus, mode tabs, the
project's name and snapshot buttons. The toolbar, canvas and library come with the features that use them.

### 1. Template model and format v2 ✅
- Templates in the model:
  - a scene tree of layers: group, rectangle, ellipse, path, image, art frame, text frame, clip group;
  - each layer has a transform, fill, stroke, opacity, visibility, lock and name;
  - all lengths in EMU (ADR 0011).
- Fills are flat colours or linear and radial gradients. Gradients were "later" in the vision, but the
  frame is designed in Hammock, so they come now.
- Bindings on properties: constant or field.
- Variant rules: ordered `condition → template, layer visibility, property overrides`. Conditions on
  fields: equals, is one of, contains, is empty, number comparisons.
- Every change goes through transactions. ChangeSets gain template keys, so views refresh only what changed.
- Format v2 with its migration; golden files for v2. ADR: template model.
- Done as ADR 0017 describes. One refinement of the plan: the template is chosen by rules on the set
  (first match wins) rather than inside variant rules. Fields bind to text now; binding other properties
  comes in step 8 with its panel, as planned.

### 2. Display list, Skia backend and golden images ✅
- `render(project, card, template) → display list`: a pure function, cached by a hash of its inputs.
- The Skia backend draws display lists to images at any DPI, with or without bleed.
- **Golden-image tests:** reference cards rendered and compared with approved images. On a difference, CI
  uploads the image, the approved image and a highlighted diff, for the lead to approve or reject.
- Golden images use invented artwork only. The lead's art never enters the repository.
- Done as ADR 0018 describes. Text is carried in the display list and drawn from step 5 on. Caching comes
  with the gallery (step 9): the inputs are immutable, so no hash is needed.

### 3. Canvas editor: view, select, transform, layers ✅
- Zoom and pan; trim, bleed and safe guides.
- Select, move, scale and rotate with handles; snapping to guides and other layers; align and distribute.
- One undo step per drag (gestures).
- Layers panel: reorder, group, hide, lock, rename.
- The canvas draws through the same renderer as the thumbnails (ADR 0009), so what you edit is what
  exports.
- Done as a Design mode beside Cards. The canvas logic is in `Hammock.Services/Design` (`DesignSession`,
  pure `TemplateEdits`, `Snapping`) and tested without a window; the view only passes pointer and keys on.
  Rectangle, ellipse and card-art frame tools came early, so there is something to arrange. Layers are
  reordered with Bring forward / Send backward (Ctrl+] and Ctrl+[) and renamed in Properties; dragging rows
  in the layers panel comes with step 4's panel work.

### 4. Canvas editor: drawing ✅
The lead has no frame design yet and will draw it in Hammock (decision F), so this step is central.
- Rectangle (with rounded corners) and ellipse tools.
- Pen tool for Bézier paths, and path editing (add, move and delete anchors; drag handles).
- Fill and stroke panel: colour (RGB or CMYK), gradients, width, join, cap, dash.
- Clipping masks; groups.
- Colour swatches shared by the project's templates, so the frame's colours are defined once.
- Done as ADR 0019 describes, with project format 3 for swatches. Pen (P) and direct selection (A) edit
  paths; the Fill and Outline panel takes colours as CMYK inks, `#RRGGBB` or a swatch name; Ctrl+7 and
  Ctrl+Alt+7 make and release clipping masks. Still to come: dragging rows in the layers panel, a colour
  picker beside the typed colours, and moving gradient end points on the canvas.

### 5. Fonts and plain text frames ✅
- Fonts from the project's `fonts/` folder (copied in, so the project is self-contained) or installed on
  the computer. A missing font is reported, never silently replaced.
- A text frame has one style (decision G): font, size, colour, alignment, vertical alignment and leading.
  Text wraps; shrink-to-fit has a minimum size; text that still doesn't fit (overset) is flagged.
- Behind the text interface from ADR 0003, so Phase 3 extends it rather than replacing it.
- Done as ADR 0021 describes, with project format 4 for font weight and italic. A new `Hammock.Text` layer
  sets text into glyph outlines; the Text tool (T) and Text panel edit frames, whose words take fields in
  braces (`{Cardname}`). Add font to project copies files into `fonts/`. Still to come: typing straight into a
  frame on the canvas.

### 6. Project graphics ✅
- Frame pieces and supporting graphics (icons, cost symbols, textures) are copied into the project's
  `assets/` folder when placed, and kept in snapshots like everything else (decision H).
- Snapshots keep and restore the project's own files beside the model: `assets/` and step 5's `fonts/`.
- PNG, JPG, TIFF and SVG; PSD as its flattened image. SVG places as editable vectors.
- Files are decoded on background threads at the size needed; Hammock notices when a file changes.
- Library choices for TIFF and PSD recorded in an ADR, licences checked (ADR 0004).
- Done as ADR 0022 describes. **Place** (Ctrl+Shift+P) copies pictures into `assets/` and turns SVG into
  editable layers; a new `Hammock.Imaging` layer reads pictures (LibTiff.NET for TIFF, Hammock's own reader
  for Photoshop's flattened picture), decoded in the background and re-read when the file changes.
  Magick.NET was tried and dropped for its bundled LGPL code. CMYK pictures are shown approximately until
  Phase 4's colour management.

### 7. Card art links (decision E) ✅
Card art is the main illustration of each card. It is large (300 dpi originals, hundreds of cards), so it
stays where the lead keeps it, outside the project, like InDesign's links.
- **Default:** the lead picks the art folder, and a name pattern built from fields finds each card's file,
  e.g. `{CardArt}.png`. The folder is stored once for the project, so moving the art means relinking
  one folder, not every card.
- **By hand:** any card can be linked to a specific file instead, where the pattern finds nothing or for
  an exception.
- **Links panel:** the status of every card's art (found, missing, changed since last seen), with
  relink and a list of cards still without art.
- **Snapshots store the links, never the art** (decision H applies to project graphics only). Restoring a
  snapshot restores its links; any art that can't be found at that path is named, and the cards show a
  clear placeholder.
- Art frames: fill, fit, or placed by hand; pan and scale; the effective ppi at print size, with a
  warning threshold.
- Large originals are decoded once at the sizes the screen needs and cached in `.hammock/` (never in
  snapshots), so a 300 dpi file doesn't slow the canvas.
- Done as ADR 0023 describes, with project format 5. Project → **Card art…** sets the art folder and file names
  (`{CardArt}.png`) and lists every card's art: found, changed, missing or not linked, with its effective
  resolution (flagged under 250 ppi). The Card art panel in Design sets the frame's fit and, for the preview card,
  links its art by hand and scales it; Direct Selection (A) drags the art in its frame, for that card only (the
  lead's choice). Restoring a snapshot names the art it can't find.

### 8. Bindings and variants in the UI ✅
- In the properties panel, any property can be bound to a field. A card picker shows the template with
  any card's data.
- A variant rules editor shows which cards each rule matches.
- Done as ADR 0025 describes, with project format 6. The **From card data** panel binds the selected layer's
  visibility ("show when"), opacity, fill, outline colour or text colour to a field; colours come from fields naming a
  swatch, `#RRGGBB` or CMYK inks. **Variant rules…** (canvas header) edits a template's rules, with how many cards each
  matches and the matching cards to show on the canvas. Deleting a field or a choice, or changing a field's type,
  lists the text, bindings and rules that use it and removes them in the same undo step.
- After the lead tried 0.5.0 the panel was replaced (ADR 0027): colours come from fields on the colour picker's
  **Colour by field** page, a **Card data** panel's fields drag onto layers, and "show when" became **Show only
  when**, a condition like a rule's (project format 7).

### 9. The whole set ✅
- Every card rendered as a thumbnail in a set gallery next to the grid, updating as you edit (the
  prioritised background rendering from ADR 0009).
- PNG export for a set: chosen DPI, with or without bleed, file names from a field pattern.
- Done as ADR 0026 describes. The **Set gallery** sits beside the grid in Cards mode (the lead's choice): clicking a
  thumbnail selects the card, a slider sets the size, and an edit redraws only the cards it changes, first.
  **File → Export set as PNG…** writes the selected set at a chosen resolution, with or without bleed, named from a
  pattern, and names any card drawn with a placeholder or a stand-in font.

### 10. Phase 2 exit demo
- An end-to-end test on an invented game: draw a frame, bind it, link art by pattern and by hand, add
  variants, render the set and compare it with golden images.
- The lead builds a real card type in a CI-built app, and judges it.
- The end-to-end test is `tests/Hammock.App.Tests/Phase2ExitDemoTests.cs`: on the Phase 1 demo's invented sheet it
  adds the app's open fonts and deck-coloured swatches, draws a frame (border to the bleed, panel, art frame, cost
  disc, keyword gem, three text frames), binds the border's fill to the deck and the gem to the keywords, adds rules
  for spells and specials, links art by pattern with one card by hand and one missing, reopens the project, and
  exports the set at 100 ppi against eight approved pictures (`tests/Hammock.App.Tests/Golden/exit-demo-*.png`).
  Waiting on the lead's judgement with a real card type.

## Decisions by the lead (2026-12-19)
- **E. Card art is linked, not copied.** The main card art stays outside the project, wherever the lead
  keeps it; Hammock stores the path and file name. Default: pick the art folder once and find each card's
  file from a field (`{CardArt}.png`); any card can also be linked by hand. On a restore, art that can't be
  found is reported.
- **F. No frame design yet:** the lead will design the frame in Hammock, so drawing tools come before
  import. PSD places as a flattened image.
- **G. Plain text frames in Phase 2;** styled rules text, keywords and symbols in Phase 3.
- **H. Snapshots keep the project's own graphics** (frames, icons, layout pieces), **not the card art.**
  Card art is too large to duplicate: snapshots store only its links. The lead: "I think the right way to
  handle the card art is outside the app."
- **I. Millimetres** are the designer's default unit (rulers, positions, sizes); points, inches and
  pixels at 300 dpi are a switch away. (2026-12-20)
- **J. Tools feel like Illustrator:** the same shortcut letters (V, A, P, M, L, T, …) and pen behaviour.
- **K. New colours start in CMYK**, since cards are printed; RGB is a switch away.
- **L. Each merged milestone becomes a GitHub release** (0.2.0, 0.3.0, …) with a Windows zip and notes on
  what's new and what to try. Since ADR 0024 a release carries installers and update packages for every system.

## Decisions Claude will record as ADRs
- 0016 Look and feel (step 0) ✅.
- 0017 Template model: scene tree, bindings, variant rules (step 1) ✅.
- 0018 Evaluation and rendering layers; display list v1; golden-image testing (step 2) ✅.
- 0019 Swatches, project format 3, path editing, paint and clipping masks (step 4) ✅.
- 0020 User preferences outside projects (the artboard's look, asked for by the lead) ✅.
- 0021 Fonts and plain text frames, project format 4 (step 5) ✅. It also records `Hammock.Text` among
  ADR 0010's layers.
- 0022 Project graphics (step 6) ✅.
- 0023 Card art links, project format 5 (step 7) ✅.
- 0024 In-app updates with Velopack (asked for by the lead, outside the steps) ✅.
- 0025 Bindings, the variant rules editor and field uses, project format 6 (step 8) ✅.
- 0026 The set gallery and PNG export (step 9) ✅.
- 0027 The designer's controls after the lead tried 0.5.0: number boxes, the colour picker, card data where the
  property lives, layer folders and Show only when, project format 7 (a point release before Phase 3) ✅.
- ADR 0015 follow-up: card art isn't versioned, so large files
  need no special storage for now (decision H).

## Risks and how they're handled
| Risk | Handling |
|---|---|
| The canvas editor is the largest UI so far | Steps 5–6 come after the model and renderer are tested; the canvas only calls tested commands. |
| Avalonia upgrades change text layout | Golden images catch it (ADR 0003 conditions). |
| PSD files vary widely | Place the flattened composite every PSD stores; separate layers later if needed. |
| Linked art moves or is renamed | One project-wide art folder to relink; a links panel lists missing art; placeholders are obvious. |
| Paths differ between computers (Windows, macOS) | Links store the folder once plus names relative to it, so relinking one folder fixes every card. |
| Big art files slow everything | Decode off the UI thread at the needed size; cache the smaller versions in `.hammock/`; ADR 0009's memory budget. |
| Lead's art is private | Golden tests use invented art; the lead's files stay in `private/` or their own project folder. |
