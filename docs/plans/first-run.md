# First run: from nothing to a set of cards

**Status:** proposed, not started. The lead asked for it as an eventual goal (2026-12-25): a flow that helps a new person
either make a card set from scratch or import a CSV.

## The aim
Someone who has never seen Hammock has a set of their own cards on screen within a few minutes, and knows where to go next. The
result is an ordinary project: nothing made this way is special or locked.

## The flow
One window with a preview of the cards beside every step. **Back** always works, and nothing is saved until the end.

1. **What have you got?** *A spreadsheet of cards* · *Just an idea* · *Show me an example*.
2. **The cards.**
   - *Spreadsheet:* pick the CSV. This is the import preview that exists, asking only what it can't guess: which column is the
     name, and which columns are choices.
   - *Idea:* tick the fields the game needs from a short list (Name, Cost, Type, Rules, Attack and Health…), name the types, and
     type two or three cards.
   - *Example:* a small invented game, complete, to take apart.
3. **The card.** Choose its size, then a starting layout from four or five. Each is drawn with the person's own cards. Hammock
   matches fields to places (name, cost, art, rules) and each match can be changed.
4. **Name it and choose its folder.** The project opens in Design with the frame selected and three things to try: change a
   colour, link the art, print a page.

## What it builds on
- Import, fields and templates as they are. The flow drives the same commands, so all of it can be undone.
- **Starting layouts** are new: templates with named places for fields. They would be useful from **New template** too, and are the
  same work as a template per card type, so that comes first.
- The Getting started page of the guide (`docs/guide/getting-started.md`) is the same path in words.

## Order of work
1. A template per card type ([built](template-per-card-type.md), 0.18).
2. Starting layouts, offered from **New template…** ([designed, building proposed](starting-layouts.md)).
3. The example game.
4. The flow, shown on the start page and as **File → New Project…**.

## For the lead to decide, when we get there
- Which four or five layouts to start with. These should be designed, not generic.
- Whether **New Project…** always opens the flow, or offers a plain empty project beside it.
