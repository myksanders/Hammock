# 0021. Fonts and plain text frames: a text layer that hands out outlines (project format 4)

- **Status:** Accepted
- **Date:** 2026-12-20

## Context
Step 5 of Phase 2 sets the words on a card: a frame with one style (decision G) that wraps, can shrink to
fit, and says when its words still don't fit. ADR 0003 chose Avalonia's text formatter and put it behind a
Hammock interface that nothing else crosses. The renderer (ADR 0018) must draw the same card on screen, in
pictures and later in the print PDF, on any thread, and a font that isn't there must never be swapped
silently. A designer also expects the font list of Adobe's apps: one entry per family, its styles beneath.

## Decision
**A text layer of its own.** `Hammock.Text` (on Model and Evaluation, using Avalonia's text types and
SkiaSharp only) is the one place outside the app that touches Avalonia. `TextEngine.Layout` takes a display
list's `TextOp` and returns Evaluation's `LaidOutText`: the glyphs as path outlines in the frame's points, the
size it was set at, and whether it is **overset** or its **font is missing**. The renderer stays font-free: it
asks `IRenderSources.Text` for outlines and fills them with the style's colour. Outlines look the same
everywhere and need no fonts afterwards.

**How text is set.**
- Words wrap at the frame's width; the line height is the size × leading.
- Left and justified lines come from Avalonia. Hammock places centred and right lines by their width without
  trailing spaces, so a space at a line's end doesn't push the words in.
- **Shrink to fit:** with a smallest size, the largest size that fits is found by halving, in steps of
  0.05 pt. Nothing goes below the smallest size.
- **Overset:** only whole lines that fit are drawn, and the frame is flagged.
- Results are remembered per words, style and frame size, so redrawing costs nothing. Layout runs on the
  UI thread (Avalonia's formatter belongs there); the app lays a card's text out when the card changes,
  and only finished outlines go to the render thread.

**Fonts.** A project's own font files live in its `fonts/` folder (`ProjectFormat.FontsFolder`; `.ttf`,
`.otf`, `.ttc`). They are copied in with **Add font to project…** (`ProjectFonts` in Services), so the
project carries them to other computers. Installed fonts come next.
- Project files are grouped by their typographic family name ("Chakra Petch", not "Chakra Petch Medium"),
  so a family appears once with all its styles. A weight is set in the file nearest to it: same slant
  first, then nearest weight.
- Installed fonts are listed only under names that really resolve to themselves (some systems list "Arial"
  and set it in another font).
- A family that can't be found is set in a stand-in and marked **missing**. The panel says so, and the
  canvas outlines the frame in the caution colour. Nothing is replaced in the template.

**The model.** `TextStyle` gains `Weight` (1–1000, 400 regular, 700 bold) and `Italic`. That changes what a
template file holds, so this is **project format 4**:
- `"weight"` is written only when it isn't 400, and `"italic": true` only when set.
- The migration from format 3 has nothing to rewrite; opening and saving upgrades a project. Hammock 0.4
  cannot open format 4.

A frame's words are typed with fields in braces, e.g. `{Cardname}: {Effect}`, with `{{` for a brace.
`TextContent` (Model) turns them into literal and field parts and back. A field is matched by name the way
the schema matches names, so a frame keeps its field when the field is renamed. Each `TextOp` remembers the
layer it came from, so the designer can say which frame on the preview card is overset.

**The designer.**
- The Text tool (T) drags out a frame. It starts with the word "Text" in the default style, in CMYK black
  (decision K).
- The Text panel edits the words, font, style, size (in points), colour (CMYK, `#RRGGBB` or a swatch),
  line spacing (as a percentage), alignment in the frame and shrink-to-fit. A swatch clicked with frames
  selected colours their words.
- The canvas marks an overset frame with Illustrator's red plus at its bottom-right corner.

## Consequences
- Phase 3's styled rules text extends `TextEngine` (runs of styles, inline symbols) behind the same
  `LaidOutText`. The renderer and the print writer don't change.
- The print PDF writer (Phase 4) draws text as outlines too. Selectable, searchable PDF text would need
  fonts embedded later; cards don't need it.
- **Project files outside the model aren't in snapshots yet.** Snapshots hold the model's files, so
  `fonts/` (and step 6's `assets/`) aren't kept or restored. Step 6 adds project files to snapshots for both
  (decision H).
- A face inside a `.ttc` collection of installed fonts may not be the one shaped. Project fonts aren't
  affected.
- The layering tests know `Hammock.Text`: it may use Model and Evaluation, plus Avalonia and SkiaSharp.
  Rendering may not touch Avalonia or HarfBuzz, so text can only come to it as outlines. This extends ADR
  0010's layers without changing its rules.
- Golden images lock the layout (`tests/Hammock.Text.Tests/Golden/text-reference.png`), so an Avalonia
  upgrade that moves a glyph is caught.
