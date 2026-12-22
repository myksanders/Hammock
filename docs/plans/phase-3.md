# Phase 3 plan — Text, the core

> Status: **agreed**, 2026-12-20; decisions M–P below were made by the project lead. Builds on Phase 2
> (`docs/plans/phase-2.md`), ADR 0003 (text route A) and ADR 0021 (plain text frames, `Hammock.Text`).

## Goal
Rules text that styles itself. Phase 3 turns a text frame from one plain style into typeset card text:
- **rich text:** bold, italic and other styles inside a frame, written in the card data as Markdown;
- **styled paragraphs:** one frame holding several fields (rules, then flavour), each in its own style;
- **symbols:** `{ATK}` in a card's data shows a small graphic from the project's symbol library;
- **keywords:** a glossary styles keywords by itself and can add reminder text;
- **Text Rules:** ordered rules, including patterns (like InDesign's GREP styles), applied to every card.

**Exit (from the roadmap):** every card in the set renders its rules text correctly with zero manual styling.

What "done" looks like to the lead, concretely:
1. Type `Gain **+5 ATK**` in the sheet (or the grid): the card shows "+5 ATK" in bold, never the stars.
2. One text frame shows the Effect, then the Flavor in italics under a thin line, then its source; an empty
   Flavor leaves no gap. The whole box shrinks together to fit.
3. Make a symbol "ATK" from a placed or drawn graphic: every `{ATK}` in the data shows it, sized to the text.
4. Add "Flying" to the keyword glossary with reminder text: every card using it shows it bold, with the reminder
   in italics after its first use.
5. A pattern rule makes every "(x)" italic across the set.
6. Text that doesn't fit is flagged in the grid and on the canvas. Click text on the card to edit it.
7. Find "Atk" across the set and replace it with "ATK", with a preview, as one undo step.

## Decisions by the lead (2026-12-20)
- **M. Symbols are written `{Name}` in card data,** as most card games write them. In a template's frame
  words, braces still name fields (`{Cardname}`); the two never mix, because a field's value is never read
  for fields again.
  *Later (2026-12-21):* in a frame's own words, a name in braces that no field has but a symbol does shows the
  symbol; a field wins over a symbol of the same name. The lead chose to keep this (ADR 0030).
- **N. Styling in card data is real Markdown** (CommonMark), "not Markdown-like": `**bold**`, `*italic*`,
  `_italic_`, backslash escapes and every edge case behave as in any Markdown tool. Hammock parses it with a
  proper CommonMark parser rather than imitating one.
- **O. Reminder text is chosen per keyword:** never, after the first use on a card, or after every use. A
  template can turn reminders off.
- **P. One frame can hold several fields as styled paragraphs:** each with its own paragraph style and an
  optional divider; empty ones disappear; they fit together.

## Out of scope for Phase 3
- Node-graph Text Rules (Phase 5). Rules here are an ordered list with friendly forms; the graph comes later.
- Right-to-left and vertical scripts. Golden tests stay Latin; Arabic and Japanese come before localization.
- Hyphenation, text on a path, text wrapping around shapes.
- Print PDF (Phase 4): text stays outlines, as ADR 0021 says.
- Markdown beyond what a card needs. Links, images, headings, code and tables aren't drawn as such; their text
  shows plainly (the ADR says exactly what).

## How the work is split
Each step is tested on its own, with golden images for anything drawn. Pull requests at natural milestones.

### 1. Rich text: runs of styles, from Markdown ✅
- A laid-out text is made of **runs**: words with a character style (font, weight, italic, size, colour,
  tracking, baseline shift, underline and strike).
- Card data is read as CommonMark (decision N) by **Markdig** (BSD-2-Clause, no dependencies): emphasis →
  italic, strong emphasis → bold, `~~strike~~`, hard line breaks and paragraphs. Template frame words are not
  Markdown: they are the frame's own text, with fields in braces.
- `Hammock.Text` lays out mixed runs in one frame: wrapping, alignment, shrink-to-fit and overset treat them
  together. Golden images lock the result.
- No change to project files yet: what a card's data means changes, not what is stored.
- Done as ADR 0028 describes. Runs carry emphasis (italic, strong, strikethrough) over the frame's style; Markdig
  reads inline Markdown and paragraphs only, so "1. Draw" or "- Discard" stay card text, and a line break typed
  in a cell stays one. Strikethrough is drawn from the font's own metrics. `rich-text-reference` locks the look.

### 2. Styles and styled paragraphs (decision P) ✅
- **Paragraph styles** shared by the project's templates, like swatches: a change to a style changes every
  paragraph using it. Styles add space before and after, alignment and a line above (divider).
- A text frame lists **paragraphs**, each a style and words with fields (`{Effect}`, `— {Flavor Source}`). A
  paragraph whose fields are all empty disappears, with its divider.
- Fitting shrinks the whole frame together, keeping each style's sizes in proportion.
- A new project format (styles, paragraph lists), with a migration that turns each plain frame into one
  paragraph.
- Done as ADR 0029 describes (format 8). Vertical alignment and shrinking moved to the frame; shrinking is a
  percentage. Editing a styled paragraph's look redefines its style; None detaches it. Character styles move to
  steps 4 and 5, where keywords and Text Rules apply them; first-line indent was dropped (rare on cards).
  `paragraph-reference` locks the look.

### 3. The symbol library (decision M) ✅
- A **symbol** is a named graphic: a placed picture from `assets/` or a drawing made in Hammock (as SVG
  imports are). The Symbols panel adds, renames and previews them.
- `{Name}` in card data shows the symbol, scaled to the text size, sitting on the baseline or centred on the
  x-height (a per-symbol choice), with optional tint by the text colour.
- An unknown `{Name}` is flagged (shown as its text in the caution colour, and listed), never dropped.
- Symbols in text are drawn in the display list as vectors or pictures, so export and print match the screen.
- Done as ADR 0030 describes (format 9). Symbols come from picture or SVG files or from selected shapes; an unknown
  name shows as typed in orange and is reported in the Text panel and export. A template's own words can show a
  symbol too, where no field has its name. `symbol-reference` locks the look.

### 4. Keyword glossary and reminder text (decision O) ✅
- The glossary lists keywords (with other spellings, e.g. "flying"), a character style, reminder text and when
  to show it: never, first use, every use. A template can turn reminders off.
- Keywords are matched as whole words, ignoring capitals, longest first; text already inside a symbol or
  Markdown code isn't touched.
- *The lead's choices (2026-12-21):*
  - Keywords are looked for only in paragraphs where they are switched on (a switch per paragraph in the Text
    panel, now called "Rules text"), so a card named "Flying Fox" keeps a plain title.
  - Reminder text is typed without brackets; Hammock shows it after the keyword in parentheses, in a reminder
    look (italic to start with) that the glossary sets for all keywords.
  - `{Name}` that no symbol has but a keyword does shows as that keyword (braces dropped, styled, with its
    reminder); a symbol of that name still wins.
  - "First use" counts once per card, reading the card's frames in order, not once per frame.
- Done as ADR 0031 describes (format 10). A keyword's look is a character style (font, weight, slant, colour, each
  optional); the glossary has one reminder style; the Keywords panel sits under Symbols. `keyword-reference` locks
  the look.

### 5. Text Rules ✅
- An ordered list of rules for the project, each scoped to all templates or some: keyword styling (step 4),
  symbol substitution (step 3), and **pattern rules**: a regular expression and a character style, like
  InDesign's GREP styles, with friendly presets ("text in parentheses → italic").
- Every rule says how many cards it touches; a pattern that can't be read is explained, not applied.
- Rules are evaluated in `Hammock.Evaluation`, pure and testable; the result is the runs step 1 lays out.
- The lead's choice (2026-12-21): text rules apply through the same switch as keywords. The Text panel's "Keywords"
  box became **Rules text**: one tick per paragraph turns on both.
- Done as ADR 0032 describes (still format 10, unreleased). Keywords and symbols keep their own panels; the Text rules
  panel, under Keywords, holds pattern rules only, with five presets, a card count per rule and a caution mark on a
  pattern that can't be used. `text-rule-reference` locks the look.

### 6. Editing text on the card; overset everywhere ✅
- Double-click a text frame on the canvas to edit the preview card's field in place (decision from the vision:
  never leave the app). Edits are card edits, undoable.
- Overset frames are marked in the card grid and the set gallery, and listed in a Problems list.
- The lead's choices (2026-12-21):
  - Text is edited in place on the Design canvas's preview card, and from the gallery: double-clicking a card
    there opens it large in a window where its text can be edited the same way.
  - Editing shows the text as stored (Markdown stars, `{Symbol}` braces) in a box over the frame, while the card
    behind it redraws as you type. Enter adds a line; Ctrl+Enter or clicking away finishes; Esc cancels.
  - Overset text gets a red mark on the card's grid row and gallery thumbnail, and a Problems list in the Cards
    view lists every overset card and frame; choosing one shows that card.

### 7. Search and find/replace ✅
- Full-text search over all fields; find and replace in chosen fields across the set, with a preview of every
  change, applied as one undo step. Whole word and match case options.
- The lead's choices (2026-12-21):
  - Find and Replace is a window (Edit menu, Ctrl+H) with find and replace boxes, options and a preview list.
  - It covers the cards chosen each time: the selected cards, this set (to start with), or every set.
  - The preview lists every change (card, field, before and after) with a tick box, all ticked to start;
    Replace applies the ticked ones as one undo step.
  - Besides Match case and Whole word, a "Use pattern" option reads the find text as a regular expression,
    as in Text rules, and the replacement can reuse what was found (`$1`).
  - "Find cards" above the grid stays the full-text search over all fields.

### 8. Phase 3 exit demo
- An end-to-end test on invented cards: Markdown styling, styled paragraphs, symbols, keywords with reminders and
  pattern rules, compared with golden images. ✅ `tests/Hammock.App.Tests/Phase3ExitDemoTests.cs`, on
  `TestData/invented-rich-sheet.csv`: a rules box of rules text and a flavour paragraph style under a line, three
  symbols, two keywords with reminders, the brackets and +N/−N text rules, Find and Replace with a pattern (one change
  unticked), a card whose text doesn't fit found in the Problems list and fixed by typing on the card, saved, reopened
  and exported; the six cards are compared with `tests/Hammock.App.Tests/Golden/phase-3-demo-*.png`.
- ✅ The lead renders their real set and judges it (the roadmap's exit: every card renders its rules text correctly
  with zero manual styling). The lead, 2026-12-22: "I think the rules text looks right." **Phase 3 is complete.**

## Decisions Claude will record as ADRs
- 0028 Rich text runs and Markdown in card data (step 1) ✅.
- 0029 Paragraphs, paragraph styles and how a frame fits them, format 8 (step 2) ✅.
- 0030 Symbols in card text, format 9 (step 3) ✅.
- 0031 Keywords and reminder text, character styles, format 10 (step 4) ✅.
- 0032 Text rules: patterns that style words, format 10 (step 5) ✅.
- 0033 Editing text on the card, and checking every card for text that doesn't fit (step 6) ✅.
- 0034 Find and Replace in card text (step 7) ✅.
