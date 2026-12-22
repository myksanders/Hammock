# 0035. Paragraphs and bullets in card text

- **Status:** Accepted
- **Date:** 2026-12-22
- **Amends:** ADR 0028 (how line ends in card data are read)

## Context
ADR 0028 read card data's Markdown so that a line end typed in a cell stayed a line break, a blank line became an
empty line, and lists were not read at all. A rules text with several abilities therefore had no way to space them
apart: a frame paragraph's space before and after (ADR 0029) only parts the frame's own paragraphs, and one field's
value is a single one of those.

After v0.9.0 the lead decided (decision S, `docs/plans/polish-0.10.md`): a return in card text starts a new
paragraph, as it does in InDesign, and bulleted lists are wanted too.

## Decision
**Reading.** In a text field's value (`CardMarkdown.Read`):
- Each line is a paragraph. A blank line between two is an empty paragraph, as two returns are, so text that relied
  on blank lines looks as it did.
- A line break inside a paragraph is written as Markdown writes one: a backslash at the end of the line (or two
  spaces). Hammock's card text boxes type it with **Shift+Enter**, so nobody needs to know the syntax; a sheet holds
  it as typed.
- A line starting `- ` is a bullet, as Markdown and most note apps write one. Only the dash: `+ 2 Movement` or
  `* see rules` at the start of a line is common card text, so those stay as typed, as do numbered lists, headings
  and quotes. `\-` types a plain dash. A line straight after a bullet, not itself one, is a plain paragraph.
- Where a paragraph starts is a run of its own (`TextRun.Mark`, a line end in the text) so keywords and text rules
  still see the value whole: a text rule's pattern sees a line end there, so a pattern for one line stops at it.

**Drawing.** The evaluator splits each frame paragraph at its marks, after keywords and text rules, into
`ParagraphOp`s marked `Continues` (the next paragraph of the same value) and `Bulleted`. The text engine:
- parts continuing paragraphs by the style's **space between**, not space before and after, which keep to the
  outside of the value as a whole; draws no line above them; and counts them as their frame paragraph, so a click
  in them still edits that field;
- sets a bullet's lines in from the frame by the style's **bullet indent**, and hangs the **bullet** mark on its
  first line at the frame's edge, in the paragraph's face and colour. With no indent set, the lines start just past
  the bullet and a space, at whatever size the text is (it shrinks with the frame).

**The look.** `TextStyle` gains `SpaceBetween` (default none), `Bullet` (default `•`) and `BulletIndent` (default
automatic). They belong to the paragraph's look, so paragraph styles share them; the Text panel shows them as
**Space between**, **Bullet** and **Indent**.

**Format 11.** The three are written only when not their defaults (`spaceBetween`, `bullet`, `bulletIndent`). A
format 10 project has none, which reads as the defaults, so the migration changes nothing but the format number.

## Consequences
- Projects look the same as before until a space between is set, with one exception: a line of card data that
  starts `- ` now shows as a bullet. That is the point of the change, and `\-` keeps a dash.
- A keyword's name can no longer be matched across a return, only across a line break, since a return now parts
  paragraphs.
- Numbered lists, nested lists and a bullet per frame paragraph (rather than per line of a value) are not offered;
  they can be added to the same mark if cards need them.
