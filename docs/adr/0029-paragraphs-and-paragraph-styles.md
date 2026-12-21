# 0029. Paragraphs in a text frame, paragraph styles, and how a frame fits them (format 8)

- **Status:** Accepted
- **Date:** 2026-12-21

## Context
A card's rules box usually holds several fields, each in its own look: a bold keyword line, the effect in the body
face, flavour text in italic under a thin rule. Until now a text frame had one style (decision G, ADR 0021), so this
took one frame per field, stacked by hand, and an empty field left a hole. Asked, the lead chose one frame holding
several fields as styled paragraphs (decision P, `docs/plans/phase-3.md`, step 2). Designers know paragraph styles
from InDesign and Illustrator: a named look that every paragraph using it follows.

## Decision
**A text frame is a list of paragraphs.** `TextLayer.Paragraphs` holds `TextParagraph`s, each its words (fixed words
and fields, as before) and its own `TextStyle`. A frame has at least one. The style gains, per paragraph:
- **Space before** and **space after**. Between two paragraphs the larger of the first's space after and the
  second's space before is used, as InDesign does; space before the first paragraph and after the last isn't added,
  so a frame's text still starts at its top edge.
- A **line above** (`ParagraphDivider`: colour, thickness, inset from each side), drawn in the middle of the space
  above the paragraph, only when a paragraph is shown before it. It is drawn under the words.

**How the words sit in the frame belongs to the frame** (`TextFit`): vertical alignment, and shrinking. Both moved
out of the style, because they are about the frame's box, not about one paragraph.

**Shrinking keeps the proportions.** `TextFit.ShrinkTo` is a fraction of the designed sizes (the panel shows a
percentage). When the paragraphs don't fit, every size, line spacing and gap is scaled by one factor, found by
halving the interval between the smallest allowed and full size down to 0.05 pt steps of the first paragraph; a
title stays twice the size of its body text however small both get. A single paragraph shrinks exactly as before
(the existing reference images didn't change). Format 7's "smallest size" became `minimumSize / size`.

**Empty paragraphs disappear.** On a card, a paragraph that names fields and whose fields are all empty (no value,
blank text, no choices) is left out, with its space and its line above. A paragraph of fixed words only always
shows. This is what lets one frame serve cards with and without flavour text.

**Paragraph styles** (`Project.ParagraphStyles`): named looks shared by all the project's templates, kept in
`project.json` beside the swatches. A paragraph may be **linked** to one (`TextParagraph.Linked`):
- A linked paragraph's own style is always kept equal to the style's look: redefining a style
  (`Transaction.UpdateParagraphStyle`) updates every linked paragraph in every template in the same edit, so files,
  undo and evaluation never need to resolve a link to know what a paragraph looks like. Evaluation resolves links
  once more on the way in, defensively.
- In the Text panel, with one frame selected, changing the look of a linked paragraph **redefines its style**: the
  whole project's paragraphs in that style follow, and the panel says so. Choosing **None** detaches the paragraph,
  keeping its look, so it can be changed alone. (Figma's and Illustrator's model, rather than InDesign's local
  overrides, which show a "+" and are easy to lose track of.)
- Below the panel, a template edit that changes a paragraph's look by hand (`TemplateEdits.SetTextStyle`, used for
  several selected frames at once) unlinks the paragraphs it changes.
- **Deleting a style** unlinks its paragraphs and leaves their look as it was, so no card changes.
- A new style is made from the chosen paragraph's look ("+" beside the list), and links it, in one undo step.

The validator checks style names are unique and given, their looks usable, their swatches present, and that every
linked paragraph names a style that exists. Snapshot messages say when paragraph styles changed.

**The display list** carries the paragraphs: `TextOp.Paragraphs` (`ParagraphOp`: rich text and style) and `TextOp.Fit`.
`LaidOutText` is a list of `InkedOutline`s, one per paragraph and per line, each with its colour, and `FittedScale`
replaces the fitted size. The renderer fills each piece in its colour.

**Format 8.** A text layer is written as `paragraphs` (each `content`, an optional `paragraphStyle` and its `style`)
and an optional `fit` (`verticalAlign`, `shrinkTo`); the project gets `paragraphStyles`. The `AddParagraphs`
migration turns each format 7 frame into one paragraph with its old words and style, and moves vertical alignment
and the smallest size into `fit`. The golden files for format 8 hold a three-paragraph frame using two styles, a
swatch-coloured line and shrinking; format 7's golden files still open as before.

**Not in this step.** Character styles (named run looks) come with keywords and Text Rules (steps 4 and 5), where
something applies them; until then emphasis comes from Markdown (ADR 0028). First-line indent was dropped: card text
rarely uses it, and it can come back as one more style field. The bound text colour and the "Set text colour" rule
colour every paragraph's words, not their lines.

## Consequences
- One frame can lay out a whole rules box, and cards with fewer fields close up by themselves.
- Restyling "Rules text" once restyles every template, as swatches do for colours.
- Text frames grew from one style to a list; code that read `TextLayer.Style` or `Content` now asks for a paragraph.
  `TextLayer.Parts` and `WithStyles` cover the common "all of the frame" cases.
- Older Hammocks can't open format 8 projects; this one opens every earlier format.
