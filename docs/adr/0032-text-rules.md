# 0032. Text rules: patterns that style words (format 10)

- **Status:** Accepted
- **Date:** 2026-12-21

## Context
Step 5 of the Phase 3 plan (`docs/plans/phase-3.md`) asks for rules that style text by pattern, like InDesign's GREP
styles: every "(x)" in italic across the set, numbers in bold, and so on, with friendly presets, a count of the cards
each rule touches, and a pattern that can't be read explained rather than applied. Keywords (ADR 0031) already style
words from a glossary in paragraphs that ask for it, and symbols (ADR 0030) already replace `{Name}`.

The lead decided (2026-12-21) that text rules apply through the same switch as keywords: the Text panel's "Keywords"
box becomes **Rules text**, and one tick per paragraph turns on both.

## Decision
**A text rule** (`TextRule`, in `Project.TextRules`, in order) has a name, a pattern, a character style (ADR 0031),
whether capitals are ignored (off to start with), whether it is on (on to start with), and the templates it applies on:
`null` for every template, new ones too, or a list. Deleting a template takes it out of every rule's list; a list left
empty applies on none, rather than silently on all. The plan's idea of one list holding keyword styling and symbol
substitution as rules too is not taken: keywords and symbols keep their own panels and their own semantics (first use,
braces), and a single list would make them harder to understand, not easier. The list here is for patterns only.

**Patterns** are .NET regular expressions (much like InDesign's GREP and Python's `re`), read culture-free, with a one
second limit per text. `TextRule.Check` says why one can't be used, as a kind (`PatternProblemKind`: empty, unreadable
with where the trouble starts, matching the empty text, too slow) that the App puts in words. Such a rule is not a
validation error: it is kept, so typing can go on, and styles nothing until fixed; the panel marks it.

**Applying** (`TextRuleStyler`, one per card, in `Hammock.Evaluation`): in paragraphs of rules text, after keywords, each
rule that applies on the card's template is matched against the paragraph's text as one string, so a match may span
emphasis, keywords and reminders. A symbol, a flagged `{Name}` and a code span each stand in that string as one U+FFFC,
so patterns for words and numbers stop at them; a symbol inside a match takes the match's look (its colour when tinted),
while a code span and a flagged name never change. Empty matches are ignored. Rules apply in the list's order, each laid
over what came before (`CharacterStyle.Over`: what a later style sets wins, the rest stays), and over a keyword's or
reminder's own look. Runs are split where the look changes and joined again where it doesn't (`TextRun.Append`), so
unstyled text compares equal to before. Compiled patterns are kept per rule list, as the keyword finder is.

**Counting**: `CardEvaluator.MatchedRules(project, card)` draws a card and collects the rules that styled something on
it; `TextRuleCommands.CountCards(project)` does so for every card. The panel counts away from the screen's thread, on
the project as it was, and a newer count replaces one still running.

**Editing** (`TextRuleCommands`, `ProjectSession.TextRules`; the Text rules panel in the Design view, under Keywords):
add from a preset (text in brackets in italic, +N and −N in bold, numbers in bold, words in capitals in bold, or an
empty pattern of one's own), rename, pattern, ignore capitals, on or off, look, font, colour, every template or chosen
ones, move up or down, delete; each one undo step. `ChangeSet.TextRulesChanged` makes such an edit a change for
validation, saving and snapshot summaries ("changed the text rules").

**Format 10** (not yet released when this landed) also gains a `textRules` list in `project.json`: `id`, `name`,
`pattern`, `ignoreCase` only when true, `enabled` only when false, `templates` only when chosen, and `style`. Paragraph
styles write `"rulesText": true` (the key was `"keywords"` before any release). The format 10 golden project gains two
rules, one at its defaults and one with every option set; `text-rule-reference` is the reference image.

## Consequences
- The plan's "every '(x)' italic across the set" is one preset and one tick per rules paragraph.
- A broken pattern never breaks drawing or saving; it shows a caution mark and an explanation.
- Counting draws every card, so a project of many thousands of cards may see its counts arrive a moment after an edit;
  drawing on screen is not held up by it.
- Matching runs again on every card drawn, so renaming or reordering rules needs no change to card data.
