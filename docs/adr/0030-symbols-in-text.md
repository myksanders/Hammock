# 0030. Symbols in card text (format 9)

- **Status:** Accepted
- **Date:** 2026-12-21

## Context
Card games put small graphics in their rules text: a cost coin, a "tap" arrow, an attack icon. The lead chose to
write them as `{Name}` in card data (decision M, `docs/plans/phase-3.md`, step 3), as most card games do. Card data is
Markdown (decision N, ADR 0028), so symbols have to fit in with emphasis, escapes and the text engine's line breaking,
and they must print exactly as they show on screen.

## Decision
**A project keeps a symbol library** (`Project.Symbols`, in `project.json` beside the swatches and paragraph styles).
A `Symbol` has a name, art, a natural size (its width and height, which give its proportions), and how it sits in text:
- **Art** is a picture from `assets/` (`PictureArt`) or a drawing (`DrawnArt`: layers in the symbol's own box). A
  drawing may hold shapes, groups and pictures, never text or art frames, and its colours are plain colours: swatches
  are resolved when the symbol is made, so a symbol looks the same in every template and can't depend on a swatch
  that is later deleted.
- **Placement**: on the baseline, as a letter stands, or centred on the lowercase letters (its middle at half the
  x-height, which is where icons among words look right).
- **Scale**: its height in text as a fraction of the text size (1 is as tall as the type is big).
- **Tint**: drawn in the colour of the words around it, keeping only its shape and transparency.

Names are matched ignoring capitals, must be unique on those terms, and can't contain braces or line breaks or start
or end with a space.

**In card data**, `{Name}` inside plain words becomes a run that stands for the symbol (`TextRun.Symbol`), keeping the
typed text and the emphasis around it. `\{` is a brace. Braces in code spans are text. A name no symbol has becomes a
run flagged as unknown (`TextRun.Unknown`): it **shows as typed, in orange** (`TextEngine.FlaggedColour`, #E8590C), on
screen and in print, is reported in the Text panel, and export lists the cards that have one. Text is never silently
dropped. Without a project to look in (a template drawn on its own), braces are just text.

**In a template's own words**, `{Name}` names a field, as before. Where no field has the name but a symbol does, it
is the symbol: the Text panel stores fixed words "{Name}", which show the symbol, and shows them back the same way. A
field wins over a symbol of the same name; `{{` still types a brace. This was not part of decision M as asked (it
said the two never mix), but designers reasonably expect "Pay {Mana}:" in a frame to work, and the rule is
unambiguous. Asked, the lead chose to keep it (2026-12-21).

**Laying out.** The text engine gives Avalonia's paragraph layout an `ITextSource` whose symbol runs are drawable
runs as wide as the symbol in proportion and `size × scale` tall, so lines break around them like words and they
shrink with the frame. The laid-out text lists each symbol's box (`LaidOutText.Symbols`, with the ink of its
paragraph) and whether anything was flagged. The engine's earlier output didn't change: the existing reference images
are identical.

**Drawing.** The renderer draws a picture symbol with the project picture fitted to its box, and a drawn symbol as its
drawing steps (made by `CardEvaluator.Inline`) scaled from its natural size; a tinted one is drawn through a layer
whose colour filter keeps the drawing's alpha and fills it with the ink (`SrcIn`). Pictures used by symbols are read
ahead with the card's other pictures (`DisplayList.SymbolPictures`), at the largest size they can be drawn; one that
can't be read draws the usual placeholder in its place in the line, and export reports the card as incomplete.

**Making symbols** (`SymbolCommands`, the Symbols panel in the Design view): from picture files (copied into
`assets/` as placing does), from SVG files (imported as layers, as placing does), or from the selected shapes, which
are copied inside the groups that hold them into a box just around them, leaving the template as it was. Rename,
delete, placement, size and tint are one undo step each. Renaming or deleting a symbol doesn't change card data:
text naming the old name shows flagged until a symbol has that name.

**Format 9** adds `symbols` to `project.json`: id, name, width, height, then placement, scale and tint only when they
differ from the defaults, then `asset` or `layers` (written as template layers are). The `AddSymbols` migration from
format 8 has nothing to change. The format 9 golden project holds a picture symbol at its defaults and a drawn, centred,
larger, tinted one holding a path and a picture.

## Consequences
- `{ATK}` in a spreadsheet becomes the attack icon on every card, sized with its text, in every export.
- A misspelt symbol is visible on the card itself, so it is caught at a glance and in the export report.
- Symbols are per project, like swatches; sharing them between projects is not offered yet.
- Renaming a symbol doesn't rewrite card data. Find and replace (step 7) is the tool for that.
- Older Hammocks can't open format 9 projects; this one opens every earlier format.
