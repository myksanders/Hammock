# 0042. Imposition: laying cards out on sheets

- **Status:** Accepted
- **Date:** 2026-12-23

## Context
A print setup (ADR 0041) says how cards sit on paper. Something has to turn a setup and a list of cards into pages:
where each card goes, how much of its bleed shows, where the cuts are marked, and where each back lands once the
paper is turned over. The PDF (ADR 0039) and Print Setup's on-screen preview must agree exactly, or the preview
would mislead.

## Decision
- **One layout, two drawers.** `Hammock.Print.Imposition.Imposer` makes `Sheet`s: plain geometry in physical units
  (card slots with their trim and visible bleed, crop lines, the slug's area). `PrintDocument.AddSheet` writes a sheet
  to the PDF and `SheetRenderer` draws it with the screen renderer. Neither decides anything about placement, and a
  test rasterizes the PDF of a sheet and compares it with the preview.
- **The grid** is as many columns and rows as fit inside the margins (or fewer, if the setup asks), centred in them.
  Touching cards share their cuts and show bleed only around the outside of the grid; cards with gutters show as much
  bleed as half the gutter, so neighbours never overprint each other (decision Y).
- **Crop marks** are drawn at every cut, outside the grid, in registration colour (all four inks) in a CMYK PDF.
  They start at the setup's offset from the trim *or past the bleed, whichever is further*: a mark printed on the bleed
  would show on the card wherever the cut strays. They are cut short at the paper's edge, and only fronts carry them.
- **Backs** (decision X) follow each sheet of fronts. For long-edge and short-edge duplex the back sheet is the front
  mirrored the way the paper turns (left to right when turning over the long edge of portrait paper, top to bottom
  otherwise), so every back lands behind its own front; the setup's back offset then nudges it to correct a printer.
  A card without a back leaves its place on the back sheet empty.
- **Cards of different sizes** never share a sheet: a new size starts a new one.
- **A page per card** (no paper) is the card and its bleed, without marks.
- **The slug** is one line of small text under the cards and their marks, on fronts only, left off when the paper
  has no room. Print only places it; the app writes its words (translatable) and lays them out like any text.
- **Which cards print** (`PrintJob`): the setup's sets in project order (all when it names none), the cards matching
  its filter, each as many times as its copies field says (an empty field prints once; zero or less, none; at most
  999).

## Consequences
- The preview can't drift from the PDF: both draw the same `Sheet`.
- Golden pictures of sheets (`tests/Hammock.Print.Tests/Golden/sheet-*.png`) show every layout change to the lead.
- Marks can sit further out than the offset asked for; the guide says so.
