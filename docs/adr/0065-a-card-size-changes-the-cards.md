# 0065. A new card size changes the cards, and a template may have its own

- **Status:** Accepted
- **Date:** 2027-01-02

## Context
A set has a card size, and so has each template (the vision asks for "card size per template"). Changing the set's size changed only what the set said: its
templates, cards and PDFs stayed as they were. Print files are no use at the wrong size, so this comes first in the [0.24 plan](../plans/print-files.md).

## Decision
- **The set's size is what its cards have unless their template says otherwise.** No new setting is stored: a template whose size isn't the set's has one of its own. So
  the project format doesn't change.
- **Changing a set's size changes the templates that have it**, and their backs, in one edit (`CardResize`). Templates with a size of their own keep it. When none has the set's
  size, which the old behaviour could leave behind, all of them change: that repairs such a set.
- **Cards outside the change never change.** A template another set uses, or a back other fronts use, is copied. A paragraph style is scaled when only changing templates use it;
  otherwise their text is unlinked.
- **Two ways to fit the design, chosen by eye:** scaled evenly, or kept as it is in the middle. Both are `LayoutSize`, which starting layouts already use (ADR 0056): what ran to the trim
  or the bleed ends exactly at the new one, longer or shorter. What hung over the bleed on purpose still does.
- **All templates of a set get one scale**, the smallest any of them needs, so type that matched between two kinds of card still does.
- **Room to spare is given up before the design is made smaller.** Scaling to the whole card would make a poker card that became tarot and then poker again a third smaller than it was.
  So the scale is worked out from what is on the card, without its backgrounds.
- **Art placed by hand keeps what was in the middle of its frame there**, and art that covered its frame still covers it. That holds for a card's own placement and for a frame's.
- **Jumbo gets ⅛ in of bleed**, as US poker does: it is an American size.

## Considered
- **Moving parts apart to fill a taller card.** Frames are made of layers on top of one another, such as text on a panel. Moving each by its own place pulls them apart.
- **Sizes from a list only.** Games use any size, and so do printers.

## Consequences
- Going to another size and back gives the same design within a tenth of a point of type, unless something was within a millimetre or so of an edge. Undo is exact.
- A copied template is a second one to keep up, until parts can be shared (0.25).
- Lengths inside a look (a shadow's distance, a grow) are scaled with the layer.
