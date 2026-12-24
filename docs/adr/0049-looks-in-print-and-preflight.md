# 0049. Looks in print: drawn once, bounded in size, checked by preflight

- **Status:** Accepted
- **Date:** 2026-12-23

## Context
Phase 5 step 6 asks that gallery and export stay responsive with heavy looks, and that preflight notes soft results
printing at a low resolution and looks that take long to draw. Measuring showed that the gallery already draws on a
background worker, redraws a card only when its drawing changes, and shares drawn looks through `LookPictures`
(ADR 0047). PDF export did not: every soft part of every card and copy was drawn and written into the file again, so
40 small cards with the same bevel took 3.5 s and made a 1 MB file. Print also had no bound on a soft part's size: at
the setup's highest resolutions a large look would need gigabytes and fail.

## Decision
- **A drawn look has one key** (`LookKey`): the effect worked out for the card, the layer's drawing, the area, the
  resolution, the proof and what the drawing takes from the sources. The screen's cache and print use the same key.
- **Print writes each key once** (`PrintObjects.Look`): a soft picture, or the grey coverage a one-ink shadow prints
  through, is drawn and stored the first time and referred to after, so a look the same on every card costs one
  drawing whatever the number of cards and copies. The same 40 cards now take 0.2 s and make a 44 KB file. A look
  that differs per card (noise, a setting wired to a field) is still drawn per card, as it must be.
- **A soft part prints with at most 12 million pixels** (`EffectPictures.MaxPrintPixels`, a card with its bleed at
  about 1,000 ppi): above that its resolution is lowered to fit, rather than failing. Every intermediate picture of a
  look is that size in half floats (ADR 0048), which sets the bound.
- **Preflight checks looks**: a soft part the bound lowers is a problem, like a low-resolution picture, with the
  resolution it prints at. A look whose drawing time, measured on the first card it's on (off the UI thread) and
  multiplied by the number of cards it differs on, reaches 20 s is a note, with that time. Looks carry the layer they
  belong to (`EffectOp.Layer`) so preflight can name it and Show can go to it.

## Consequences
- Exports with shared looks are much faster and smaller; preflight warns before an export that will be slow.
- Drawing looks in parallel during export is left for later: export already runs off the UI thread with progress,
  and preflight now says when it will take long.
- The time in the note depends on the computer, and preflight itself draws each looked layer once at print resolution.
