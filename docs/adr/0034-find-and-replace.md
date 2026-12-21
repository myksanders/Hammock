# 0034. Find and Replace in card text

- **Status:** Accepted
- **Date:** 2026-12-21

## Context
Step 7 of the Phase 3 plan (`docs/plans/phase-3.md`) asks for a full-text search over all fields, and for find and
replace in chosen fields, with a preview of every change, applied as one undo step, with Whole word and Match case
options. "Find cards" above the grid already searches every field's value as shown, so the search half was done in
Phase 1.

The lead decided (2026-12-21):
- Find and Replace is a window, opened from the Edit menu or with Ctrl+H.
- It covers the cards chosen each time: the selected cards, this set (to start with), or every set.
- The preview lists every change with a tick box, all ticked to start. Replace applies the ticked ones as one undo
  step.
- A **Use pattern** option reads the find text as a regular expression, as in text rules (ADR 0032). The replacement
  can reuse what was found (`$1`).

## Decision
**Only text fields** (text and multi-line text) are searched, and the window lists them with ticks. A number replaced
as text could stop being a number. A choice replaced on some cards would leave values the field doesn't offer, and the
fields editor already renames a choice on every card, and in every rule, at once. The window says where those changes
are made instead.

**Matching** (`FindReplace`, Services) builds one regular expression:
- Plain words are escaped, so brackets and dots are just characters. In a plain replacement, `$` is a dollar sign.
- A pattern is checked as text rules check theirs (`TextRule.Check`). One that can't be read, or that matches the
  empty text, is explained and finds nothing.
- Whole word wraps the expression in `(?<!\w)…(?!\w)`. This works for words that start or end with a non-letter,
  where `\b` would not.
- Capitals are ignored unless Match case is on. Matching is culture-free, as for text rules.
- Each field's text has one second. A pattern that takes longer on some card stops the search and is called too
  slow.

The search runs on the raw stored text, Markdown stars and `{Symbol}` braces included, as the lead types and sees it
in the grid and in the on-card edit box (ADR 0033). So finding `**` or `{ATK}` works as expected.

**The preview** is computed afresh whenever an option, the cards or the fields change. Each change shows the card,
the field and the words around the first match, before and after. The window is modal, so the document can't change
between preview and replace.

**Replacing** (`ProjectCommands.ReplaceText`) sets every ticked field in one transaction labelled *Replace Text*.
Text replaced by nothing empties the field, as clearing a cell does. Afterwards the window looks again and says how
many changes it made, so a second Replace never applies stale changes.

## Consequences
- Renaming across a set or a whole project is one step, seen in full before it happens, and undone in one step.
- Patterns use the same syntax as text rules, so one thing is learnt once.
- Numbers, choices and yes/no values keep their own editors.
