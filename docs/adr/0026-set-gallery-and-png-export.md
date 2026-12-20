# 0026. The set gallery beside the grid; exporting a set as PNG files

- **Status:** Accepted
- **Date:** 2026-12-20

## Context
Step 9 of Phase 2 shows the whole set: "every card rendered as a thumbnail in a set gallery next to the grid,
updating as you edit (the prioritised background rendering from ADR 0009)", and "PNG export for a set: chosen DPI,
with or without bleed, file names from a field pattern". The lead chose where the gallery goes (2026-12-20):
**beside the grid in Cards mode**, as a split view, where clicking a thumbnail selects its row and a slider sets the
thumbnail size.

## Decision
**The gallery.** Cards mode has four columns: sets, the card grid, the set gallery and the card's details. The
gallery shows the cards the grid shows (the selected set, after the grid's filter) in the grid's order, each under
its name. Choosing a thumbnail selects that card's row, and selecting a row in the grid selects its thumbnail. A
slider sets the width (80 to 360 points, 150 to start). While the set has no template the gallery says how to make
one.

**Drawing thumbnails** (`SetThumbnails`) follows ADR 0009 in a smaller form:
- Each card is evaluated (bindings and rules, ADR 0025) and its text laid out on the UI thread, where the document
  and the typesetter live; one background worker draws it with Skia. Drawing is the slow part.
- A card is drawn again only when what it shows changed: its display list (records compare by value), the pictures,
  art or fonts it is drawn with, or the thumbnail size. An edit to one card redraws only that card.
- Redraws of cards already shown (the ones just edited) go ahead of first drawings, so an edit appears at once even
  while a large set is still being drawn. First drawings go in the set's order, so the top of the gallery fills first.
- A drawing that is out of date by the time the worker reaches it is skipped, and one that finishes out of date is
  dropped, so a quick run of edits draws each card once.
- Thumbnails are drawn at twice the width shown, so they are sharp on high-density screens.

What ADR 0009 describes and this doesn't do yet: several resolutions per card, dropping work for cards scrolled out
of view, and a memory budget. One thumbnail at the starting size is about 0.5 MB, so a set of 300 cards keeps about
150 MB; the gallery's list draws every item rather than only the visible ones. This is enough for the sets of a few
hundred cards Phase 2 targets; the canvas of Phase 4 (the full ADR 0009 design) replaces it if sets grow.

**PNG export** (File → Export set as PNG…) writes every card of the selected set:
- At a chosen resolution (36 to 2,400 ppi, 300 to start), with or without the bleed (on by default, since printers
  want it). The window shows the pixel size a card will have. Sizes round up, so a card is never cut short.
- Each file's name comes from a pattern typed like a text frame's words (`{Name}`, `{Set} – {Name}`), starting with
  the first text field. Characters no system allows in a file name become `_`; names reserved by Windows (`CON`,
  `NUL`, …) get `_` after them; an empty name becomes the card's place in the set (`001`, `002`…); two cards with the same name get " (2)",
  " (3)", compared ignoring capitals, since Windows and macOS do. Files already in the folder with those names are
  replaced, as the window says.
- Each PNG records its resolution (a `pHYs` chunk), so Photoshop and print shops open it at the right size. The
  chunk is written by Hammock (`PngFiles`) since Skia's PNG encoder doesn't write one; no package is added.
- Cards are drawn one at a time in the background, each picture and piece of art read at the size the resolution
  needs (capped at 16,384 px), so hundreds of large cards never sit in memory together. Graphics the cards share
  are read once for the whole export. Exporting can be cancelled.
- Nothing is silently wrong: the result names the cards drawn with a placeholder (art or a picture that is missing
  or can't be read), the cards drawn with a stand-in font, and how many cards were skipped because their set has no
  template.

## Consequences
- The lead can see the whole set change while editing a template or a card, and hand finished PNGs to a printer or
  a playtest tool.
- Thumbnail memory grows with the set (above); the full canvas of ADR 0009 is still to come.
- Export is PNG only; PDF and print sheets (with crop marks) are later phases.
