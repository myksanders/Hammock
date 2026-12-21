# 0031. Keywords and reminder text (format 10)

- **Status:** Accepted
- **Date:** 2026-12-21

## Context
Card games name their rules with keywords ("Flying", "First strike") and often follow a keyword with reminder text
that explains it: "Flying (This can't be blocked except by units with Reach.)". The Phase 3 plan (step 4,
`docs/plans/phase-3.md`) asks for a glossary that styles keywords by itself, so card data needs no manual styling,
and decision O lets each keyword choose when its reminder shows: never, after its first use on a card, or after every
use, with a template able to turn reminders off. Character styles, deferred from step 2 (ADR 0029), arrive here,
because keywords are the first thing to apply one.

The lead decided four details (2026-12-21):
1. Keywords are looked for only in paragraphs that switch them on, so a card called "Flying Fox" keeps a plain title.
2. Reminder text is typed without brackets; Hammock adds them, in a reminder look set once for the whole glossary.
3. `{Name}` that no symbol has but a keyword does shows as the keyword.
4. "First use" counts once per card, not once per frame.

## Decision
**A character style** (`CharacterStyle`) says how some words differ from their paragraph: a font family, a weight,
italic or upright, and a colour, each optional; what it leaves out stays the paragraph's. It is a set of overrides,
not a full look, so a bold keyword stays bold in any paragraph whatever its font or size. Emphasis typed in card data
(`**`, `*`, ADR 0028) still applies on top: `**Flying**` is a bold keyword made stronger, `*Flying*` swaps its slant.
Its colour may be a swatch, resolved when a card is drawn; deleting the swatch keeps its colour in place, as for
templates and paragraph styles.

**The glossary** is `Project.Keywords`, in order. A `Keyword` has a name, other spellings ("flies"), a character style
(bold to start with), reminder text, and when the reminder shows (`ReminderUse`: never, first use, every use; first
use to start with). Every name and spelling is unique across the glossary, ignoring capitals, and is one line of
words without braces (braces name symbols). `Project.ReminderStyle` is the character style of every reminder: italic
to start with.

**Where keywords are found.** `TextStyle.Keywords` switches a paragraph on (decision 1). It belongs to the paragraph's
look, so a paragraph style for rules text carries it, and switching it in the Text panel redefines a linked style as
any other look does. In those paragraphs, a keyword's name or spelling is found as whole words (no letter, digit or
underscore either side), ignoring capitals; where two could match at the same place the longest wins ("First strike"
before "First"); a space in a keyword matches any run of spaces or a line break, since text wraps. Only plain words
are searched: never a symbol, a flagged `{Name}`, a Markdown code span (now a run of its own, `TextRun.Verbatim`), or
words already styled as a keyword or reminder. A keyword written across two runs of different emphasis
(`**Fly**ing`) isn't found; card data doesn't write keywords that way.

**Braces** (decision 3): a `{Name}` no symbol has, but a keyword's name or spelling matches, shows as the keyword,
braces dropped, in its style, with its reminder, in any paragraph, switched on or not: the braces ask for it. A symbol
of the same name wins, as it always did. In a template's own words the Text panel accepts `{Name}` for a keyword too,
where no field or symbol has the name (a field still wins, as in ADR 0030).

**Reminder text** follows the keyword: a space, an opening bracket, the reminder read as card data is (Markdown and
symbols, never keywords), and a closing bracket, all in the reminder style (decision 2). It shows after every use, or
after the first use on the card only, or never. A template's `Reminders` (on to start with) turns it off for every
card drawn with it; keywords are still styled.

**First use** (decision 4) is counted across the card. `CardEvaluator` makes one `KeywordStyler` per card and passes the
visible text frames through it in reading order: by their top edge on the card, then their left edge, and each frame's
paragraphs top to bottom. Hidden frames and paragraphs that disappear (ADR 0029) don't count. The evaluator styles the
frames first and keeps their paragraphs by layer, then draws the layers in their usual order. The pattern that finds
the glossary's words is made once per glossary (the project's list is the same object until it is edited) and shared
by every card drawn from it.

**Runs.** `TextRun` gains `Style` (the character style, colours resolved) and `Verbatim`. Runs join only when their
emphasis, style and verbatim mark are the same (`TextRun.Append`, now shared). The text engine resolves a styled run's
face from the style's family, weight and slant, then emphasis; a run in another colour gets its own brush, which marks
its glyphs through Avalonia's layout, so its outlines become a piece of their own in that colour. A tinted symbol
among coloured words (in a reminder, say) takes their colour. Unstyled text lays out exactly as before: the earlier
reference images are unchanged.

**Editing** (`KeywordCommands`, `ProjectSession.Keywords`; the Keywords panel in the Design view, under Symbols): add,
rename, spellings, look, font, colour, reminder, when to show it, delete and reorder, each one undo step; the reminder
look for the whole glossary; and the open template's "Reminder text on this template". Setting spellings leaves out
blanks, repeats, the keyword's own name and other keywords' words, and the panel says which. The Text panel's
**Keywords** box switches a paragraph on. `ChangeSet.KeywordsChanged` covers the glossary and the reminder style, so
such an edit is a change for validation, saving and snapshot summaries.

**Format 10** adds to `project.json` a `keywords` list (id, name, `spellings` when there are some, `style`,
`reminder` when there is one, `showReminder`) and `reminderStyle` when it isn't the plain italic every project starts
with; a character style writes only what it changes (`font`, `weight`, `italic`, `colour`). A paragraph's style writes
`"keywords": true` when on, and a template `"reminders": false` when off. The `AddKeywords` migration from format 9 has
nothing to change. The format 10 golden project has two keywords (one bold in a swatch with a spelling and a reminder,
one in its own face and colour, never reminded), a grey italic reminder style, the Body style switched on and the unit
template's reminders off. `keyword-reference` is the reference image.

## Consequences
- The exit test's "Flying" (`docs/plans/phase-3.md`) works: add it to the glossary with reminder text, tick Keywords
  for the rules paragraph, and every card shows it bold, explained the first time.
- `{Flying}` in the lead's sheet stops showing in orange once Flying is a keyword.
- Character styles exist only inside keywords and the reminder style for now. Text Rules (step 5) will apply them by
  pattern; a list of named character styles shared like paragraph styles can come then if rules need one.
- Matching is per paragraph run; Text Rules will use the same kind of pass over runs.
- Renaming a keyword doesn't change card data; nothing needs to, as the text is matched afresh on every card.
- Older Hammocks can't open format 10 projects; this one opens every earlier format.
