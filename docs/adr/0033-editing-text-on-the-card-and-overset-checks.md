# 0033. Editing text on the card, and checking every card for text that doesn't fit

- **Status:** Accepted
- **Date:** 2026-12-21

## Context
Step 6 of the Phase 3 plan (`docs/plans/phase-3.md`) asks for two things. First, a card's text should be editable on
the card itself, so the lead never has to leave the drawing to fix a word. Second, text that doesn't fit its frame
("overset", in InDesign's word) should be visible for the whole set, not only on the card previewed in Design.

The lead decided (2026-12-21):
- Text is edited in place on the Design canvas's preview card. Double-clicking a card in the set gallery opens it
  large in a window where its text can be edited the same way.
- The edit box shows the text as stored (Markdown stars, `{Symbol}` braces), and the card behind it redraws as you
  type. Enter adds a line; Ctrl+Enter or clicking away finishes; Esc cancels.
- Overset text gets a red mark on the card's grid row and gallery thumbnail. A Problems list in the Cards view lists
  every overset card and frame; choosing one shows that card.

## Decision
**What a double-click edits.** A text frame shows template words and fields, in paragraphs, and paragraphs whose
fields are all empty are left out (ADR 0029). `CardEvaluator.ShownParagraphs` gives the template paragraph behind each
one drawn. The text engine reports where each drawn paragraph starts (`LaidOutText.ParagraphTops`, `ParagraphAt`). From
the clicked paragraph, `CardTextTargets.At` (Services) picks that paragraph's first text field. If the paragraph has
none, it picks the frame's first, and it lists every text field of the frame. When there are several, the edit box
offers a field chooser. Only text and multi-line text fields are typed on the card. Numbers, choices and yes/no
values keep their own editors in the grid and the card panel: typing them as free text would only invite values that
aren't allowed. A frame with no text field explains this in the status bar instead of opening.

**Editing is a preview, then one edit.** While the lead types, nothing in the document changes. The card is drawn
from a copy whose field holds what's typed (`CardTextEditor.Preview`), so there are no undo entries per key and
nothing is saved mid-word. Finishing makes one ordinary card edit (`ProjectViewModel.SetValue`), so it's undone like a
change in the grid. Cancelling drops the copy. Switching fields in the chooser keeps the field being left, as one
edit. Leaving the preview card, the template or the window finishes first. Emptying the box empties the field, as
clearing a cell does. In a one-line field Enter finishes, since there is no second line to add.

**Where the box goes.** The box sits just under the frame, as wide as it, and above the frame when there's no room
below. It never covers the frame, so the text being typed is seen drawn as it will print, fit and all. It follows
the card as the canvas pans and zooms.

**The card window** (`CardWindowViewModel`, `CardWindow`) draws one card with the same canvas, renderer and
markers as Design, without a design session (so no selection or tools). It follows changes to the document, fonts and
pictures, steps through the gallery's cards (Previous, Next, the arrow keys), and closes if its card is deleted. It's
modal, like the app's other windows, so the document can't change under it from elsewhere.

**Overset checks** (`TextChecks`, App) lay out every card of the project through the shared typesetter, in batches of
about 12 ms on the UI thread. The typesetter's font library belongs to the UI thread, as the gallery's drawing already
does. Only the cards an edit touched are checked again when only cards changed. Otherwise every card is checked,
skipping those whose drawing is unchanged. The results mark grid rows and thumbnails and fill the Problems list. The
list covers all sets, so a problem in a set not on screen is still found.

## Consequences
- The lead edits wording where they see it, and the result (fit, emphasis, symbols, keywords) shows while typing.
- Every overset card in the project is findable, and a click shows it.
- Other kinds of fields are still edited in the grid or the card panel. If the lead asks, a chooser for choice
  fields could be added to the edit box later.
- The format is unchanged: this is all editing and display.
