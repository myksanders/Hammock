# 0038. Editing symbols in place

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
Decision Q asks for symbols to be edited where they are drawn, as Illustrator edits a symbol: double-click a drawn
symbol and it opens alone, in isolation mode, with every tool; every card that shows it updates. Hammock's design
canvas, its tools (`DesignSession`) and its panels all work on a **template**: they read it with
`TemplateCommands.Get` and write it back through `TemplateCommands` (whole edits and drags alike). A symbol's drawing
(`DrawnArt`) is a list of layers in the symbol's own box, kept in the project's symbol library, not a template.

Three ways were weighed: teach every tool and panel about a second kind of document; copy the symbol into a
temporary template and copy it back when done; or let the symbol be **seen as a template** wherever templates are
read and written.

## Decision
**A drawn symbol has a template view.** `SymbolDrawings.View` makes a template from the symbol: the symbol's ID as
its template ID (no template has it), the symbol's name, its box as the card, no bleed or safe area, and its layers.
`TemplateCommands` reads a template ID it can't find among the project's templates as a symbol's view, and writes a
view back into the symbol (`SymbolDrawings.Write`) in the same transaction: every edit is one undo step on the
project, as any other, and every card showing the symbol redraws at once.

Writing back keeps the symbol's rules: its colours are made plain (swatches resolved), as when a symbol is made from
layers; and a view that gained what a symbol can't hold (text or art frames, which the project validator refuses;
rules, links to fields, show conditions, guides or a reminder setting, which `Write` refuses) is not written. So the
app puts those tools and panels away while a symbol is open, and a drag that would add one shows nothing.

**The app** opens a symbol in a design session of its own, on the view's ID, and shows it in isolation mode: the
isolation bar starts with the template it came from, then "Symbol: name", then any group inside. Esc, a double-click
on nothing, or the template's step on the bar goes back to the template. A symbol that disappears while open (its
making undone) closes it.

A **picture symbol** can't be drawn on: double-clicking it replaces its art from a file (`SymbolCommands.ReplaceArt`),
keeping its name, placement, size in text and tint. An SVG file makes it a drawn symbol.

## Consequences
- No file format change: symbols are stored as before.
- Every existing tool works in a symbol for free, and any new one will, as long as it edits through
  `TemplateCommands`. Edits made straight on the project's templates (`Transaction.UpdateTemplate`) don't reach a
  symbol's view; none of the canvas's do.
- A symbol's box (its natural size, which sets its proportions in text) isn't changed by editing, even when shapes
  are drawn past it. Fitting the box to the drawing could be a later command.
