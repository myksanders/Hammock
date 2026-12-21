# 0028. Rich text: runs of emphasis, read from Markdown in card data

- **Status:** Accepted
- **Date:** 2026-12-21

## Context
Phase 3 starts by letting card text style its own words (`docs/plans/phase-3.md`, step 1). The lead keeps the card
data in a Google Sheet, so styling must be typeable in a cell. Asked how, the lead chose Markdown and added: "Lets
implement markdowns text styling, not markdown-like" (decision N). Until now a text frame had one style and its
words were one string (ADR 0021).

## Decision
**Runs in the display list.** `TextOp` carries `RichText`: a list of `TextRun`s, each words with an `Emphasis`
(italic, strong, strikethrough, combinable) over the frame's `TextStyle`. Emphasis is relative, as in typesetting:
- **Strong** sets the run bold (700), or black (900) when the frame is already bold; the font library picks the
  nearest face the family has.
- **Italic** swaps upright and italic, so emphasis inside an italic frame stands upright.
- **Strikethrough** draws a line at the position and thickness the font gives (a third of the size up and a
  twentieth thick when it gives none), across the run's advance without its trailing spaces.

Step 2's character styles extend the run's style; the display list's shape stays the same.

**Markdown, read by a real parser.** `CardMarkdown` (Evaluation) reads a **text field's value** with **Markdig**
1.8 (BSD-2-Clause, no dependencies; licence in `licenses/markdig.txt`), a CommonMark parser, so emphasis follows
CommonMark's rules exactly rather than an imitation: `*…*` and `_…_` italic, `**…**` and `__…__` bold, nesting,
backslash escapes, character references (`&amp;`), the rules for flanking delimiters (`2 * 3` and `snake_case`
stay as typed), and GitHub's `~~…~~` for strikethrough.

Card text is a few lines in a frame, not a document, so Hammock reads Markdown's **inline** syntax and only one
kind of block, the paragraph. Each choice keeps typed text visible rather than turning it into something else:
- **Block syntax isn't read:** headings, lists, quotes, code blocks, thematic breaks, HTML blocks and setext
  underlines. "1. Draw a card", "- Discard", "# targets" or "> Quoted" at the start of a cell show as typed.
- **A line break typed in a cell stays a line break** (as GitHub's comments treat them), because a line break in
  a spreadsheet cell is meant; plain CommonMark would join the lines. A blank line separates paragraphs, shown as
  an empty line until paragraph styles (step 2) give paragraphs their own spacing. A backslash or two spaces at a
  line's end also break the line, as in CommonMark.
- **Code spans** show their words without the backticks and unread, the way to show `**` literally.
- **Links** and images show their text; autolinks show their address; **inline HTML** shows as typed.
- Anything else Markdig produces is shown as it was typed (precise source positions keep the original text).
  Nothing typed is ever dropped. A link reference definition on a line of its own (`[a]: url`) is the one
  construct CommonMark removes; it is not card text in practice.

**What is read as Markdown.** Only the value of a text field (`TextValue`): the card's data. The template's own
words in a frame (literal text with fields in braces) are shown as typed, since the designer styles them with the
frame's style. Numbers, choices and yes/no values are never read as Markdown. Each field's Markdown is read on its
own, so emphasis can't run from one field into the next. Lines end in `\n` whichever computer typed them.

**Layout.** `TextEngine` sets the frame's words as one string with Avalonia's text style overrides
(`ValueSpan<TextRunProperties>`) for each emphasised run, so runs share lines, wrap and justify together, and
shrink to fit together. Results are remembered per rich text, so changing only emphasis lays the frame out again.
A face that can't be found for a run marks the frame's font missing, as for the frame's own face.

## Alternatives considered
- **A Markdown-like syntax of our own** (stars only, no rules for flanking): fewer surprises in odd cases, but not
  what the lead asked for, and an imitation drifts from what people know from other tools.
- **CommonMark in full, block syntax included:** would turn "1. Draw a card" into a numbered list and "- Discard"
  into a bullet, and join lines typed in a cell. Card text would then change look by accident.
- **HTML tags** (`<b>…</b>`), as some card tools use: wordier to type in a spreadsheet; the lead chose Markdown.

## Consequences
- **Project files don't change.** What a card's text means changes: a text field's stars and underscores now
  style words instead of showing. The lead's sheet has none today, so no card changes look; a card that relied
  on showing `*` must escape it (`\*`) or put it in backticks.
- Text frames whose card data has no Markdown look exactly as before: the approved `text-reference` picture is
  unchanged. `rich-text-reference` locks the look of emphasis.
- The Evaluation layer may use Markdig (architecture tests); it stays free of files and UI.
- Strong text in a family without a heavier face than the frame's looks the same as the frame (Chakra Petch stops
  at bold). Hammock doesn't fake a heavier weight.
- Symbols (`{Name}`, step 3) aren't Markdown and pass through untouched for the symbol rules.
