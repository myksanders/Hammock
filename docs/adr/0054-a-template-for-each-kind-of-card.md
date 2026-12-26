# 0054. A template for each kind of card

- **Status:** Accepted
- **Date:** 2026-12-25

## Context
A set could already hold rules that choose a template by a card's data, but nothing in the app could set them. Design showed
one template for the whole set. Games have units, spells, sagas, double-faced and landscape cards in one set.
The plan is `docs/plans/template-per-card-type.md`.

## Decision
- **The rules stay as they are; the app reads them as a table.** `TemplateUse` splits a set's rules into exceptions, a
  template for each value of one field, and one for every other card. It writes them back in that order. Any list of rules reads as such a
  table and gives every card the same template as before. A rule every card meets counts as the template for every other card.
- **One window decides for the whole set**, and applies as one undo step, new templates included.
- **A new template is a copy, not a link.** Parts shared by several templates would need their own idea of overrides. Real sets
  should show which parts need it first.
- **Design follows the card, not the other way round.** Selecting another card opens the template it is drawn with, and so does
  changing the shown card's data. A change to the rules leaves the open template open.
- **Preview with follows the card too** (changed 2026-12-26). At first a card chosen there was tried on the open template. In a set with
  a template for each card, that drew one card's words on another's design, and looked broken. Now it opens the card's template. A lock beside
  the list keeps the open one, for trying it on other cards, and a template no card uses yet is always kept. The list groups the
  cards by template in an order that never changes, so the mouse wheel walks through all of them.
- **Copied layers carry what the template says about them**: field links, show conditions, looks and variant rules. They live in the open
  project, not on the system clipboard, since they refer to its fields, pictures and swatches. Pasted into a drawn symbol they come without
  any of that, and text and card art are refused, as a symbol looks the same on every card.
- **A sideways card is a template with width and height swapped.** A back may be its front's size, or that size turned.
- **Sheets are laid out for the set's card size, and cards of that size turned are turned to fit**: fronts clockwise, backs anticlockwise,
  so a back's top meets the same edge as its front's on the cut card, whichever way the paper is flipped.
  Preview, PDF and proof use the same placement.

## Consequences
- The project format doesn't change (still 16). Hammock before 0.18 refuses only a project where a front and its back differ in orientation.
- Sideways and upright cards share sheets and cuts. Exported PNG files keep landscape cards landscape.
- Keeping five copied frames in step is work by hand until parts can be shared.
