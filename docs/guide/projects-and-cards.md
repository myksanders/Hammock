# Projects, sets and cards

[← Hammock guide](README.md)

## Projects

A Hammock project is a **folder**. Keep each game in its own folder, wherever you like (a synced drive works).

- **File → New Project…** (Ctrl+N) starts one from a spreadsheet, an idea, an example, or nothing. See
  [Getting started](getting-started.md).
- **File → Open Project…** (Ctrl+O) opens a project folder. The start screen also lists your recent projects.
- **File → Close Project** closes it.

Inside the folder you'll see `project.json`, `schema.json`, and folders such as `cards/`, `templates/`,
`assets/` (placed pictures) and `fonts/`. You can look, but edit your project in Hammock, not by hand. The
`.hammock/` folder holds Hammock's working files (such as shrunk copies of card art); it's safe to delete and
is never part of a snapshot.

### Saving

There is no Save command: Hammock saves by itself a second after you stop editing, and at least every ten
seconds while you keep going. The bottom-left corner says **All changes saved**, **Saving…**, or, if
something went wrong (a full disk, a folder that disappeared), **Not saved** with a message. Nothing is lost
in that case: your changes stay open and Hammock tries again at your next change.

When Hammock can't do something you asked, a message under the top bar says why. It goes by itself after a few
seconds or when you switch tools. A message about something that failed (a save, an import, opening a project)
stays until you close it with its ×.

### Undo

**Edit → Undo** (Ctrl+Z) and **Redo** (Ctrl+Y or Ctrl+Shift+Z) cover everything you do to a project: card
edits, fields, imports, design changes, even restoring a snapshot. The menu names the step, for example
"Undo Delete Cards". Undo lasts until you close the project; snapshots are how you keep checkpoints longer.

## Fields: your card data's columns

**Project → Fields…** defines the columns every card has. (A new project has none: its empty card grid offers
**Add fields…** and **Import CSV…**, which makes a field of each column.) Each field has a kind:

| Kind | For | |
|---|---|---|
| Text | Names, flavour text | |
| Multi-line text | Rules text | |
| Number | Cost, power | |
| Choice | Type, rarity | One of a list you define |
| Several choices | Keywords | Any number from a list |
| Yes / no | "Is legendary" | A tick box |

In the Fields window you can add, rename, reorder (**Move up / Move down**) and delete fields, and for Choice
fields add, rename and remove the choices.

**Change type…** turns a field into another kind and shows you first what happens to the values: how many
are kept as they are, kept in another form (text that isn't a number becomes a placeholder), or can't be
kept. When choices look alike ("fire", "Fire "), it offers to merge them.

Deleting a field, or a choice, that a template uses lists those uses (text in a frame, a colour taken from
it, a variant rule) and removes them in the same step. One Undo brings everything back.

## Sets

The **Sets** panel on the left of the **Cards** tab lists your sets with their card count and size.

- **Add set…**, **Rename…**, **Delete…** (when it has cards, you choose: move them to another set, or delete
  them too).
- **Card size…** offers the common sizes (Poker 63 × 88 mm, US poker 2.5 × 3.5 in, Bridge, Japanese, Tarot, Mini
  American, Mini European) or a custom size. Type millimetres, or a number with a unit such as `2.5in`. **US poker** is what American card
  printers cut. New templates for it have ⅛ in of bleed, so a picture exported at 300 ppi with bleed is 825 × 1125 pixels.

## The card grid

The middle of the Cards tab is a grid of the set's cards, one column per field.

- **Add card**, **Duplicate**, **Delete**, and **Move to set…** work on the selected cards.
- Click a column heading to sort by it. Drag a column's edge to widen it.
- Select several cards with Shift-click or Ctrl-click (Cmd on a Mac).
- **Find cards** (Ctrl+F) shows only the cards with a value containing what you type, in any field. The
  count reads "5 of 120 cards" while it's on. The **×** in the box (or Esc) clears it.

The **Card** panel on the right shows the selected card's fields as a form. With several cards selected,
what you type applies to all of them, and fields where they differ say **Several values**. This is how to
bulk-edit: select, then change.

## Find and Replace

To change words across many cards at once, such as renaming "Goblin" to "Orc" everywhere, choose
**Edit → Find and Replace…** (Ctrl+H).

![Find and Replace](images/find-replace.png)

- Type what to find and what to put in its place. The list below shows **every change before anything
  changes**: the card, the field, and the words around it, before (struck through) and after.
- **Match case**: capitals must match. **Whole word**: "art" doesn't find "start".
- **Use pattern** reads the find text as a pattern, as in [Text rules](designing-templates.md#text-rules-styling-by-pattern):
  `\d+` finds numbers. In the replacement, `$1` puts back what the first brackets found, so finding
  `(\d+) damage` and replacing with `$1 {DMG}` turns "Deal 3 damage" into "Deal 3 {DMG}".
- **Look in** chooses the cards: the selected cards, this set (to start with), or every set.
- **Fields** chooses which text fields to look in. Numbers, choices and yes/no values aren't searched:
  rename a choice everywhere in **Project → Fields…**, and change numbers in the grid.
- Every change is ticked to start. Untick any you want to leave as they are, or use **Tick all / none**.
- **Replace ticked** makes the ticked changes as one step: one **Undo** puts them all back.

## Importing and exporting CSV

Hammock reads and writes CSV, the format Google Sheets and Excel export.

**File → Import CSV…** (or **Import CSV…** above the card grid) opens a preview before anything changes:

- Each column of the file has a row: its examples, and what it **Becomes**: an existing field, a **New
  field** (you choose the name and kind), the **Hammock ID**, or **Don't import**.
- **Into set**: which set receives the cards.
- **Find existing cards by**: to update cards you imported before rather than adding them again, choose the
  Hammock ID column (if your sheet has one from an earlier export) or a field such as Name. "Don't match"
  makes every row a new card.
- Options: remove spaces around values, skip empty rows, merge look-alike choices, and **Delete cards of this
  set that aren't in the file** (off unless you tick it).
- The rows list says what will happen to each row (New, Changed, Unchanged, Left out) and warns about
  anything odd, such as rows with no name or a file that isn't UTF-8. Untick a row to leave it out.

**Import** does it all as one step you can undo, then sums up: "12 new, 3 changed, 105 unchanged…".

**File → Export CSV…** writes the cards of every set, with a Hammock ID column first. Edit the file elsewhere and import it
again, matching by Hammock ID, to bring the changes back.

## Snapshots

A snapshot is a named checkpoint of the whole project: cards, fields, templates, swatches, placed pictures
and fonts. Take one whenever you reach a point you may want to come back to.

- **Project → Take snapshot…**, or the camera button at the top right. Describe it so you can find it
  later. If nothing changed since the last one, Hammock says so and takes none.
- **Project → Snapshot history…**, or the clock button, lists your snapshots, newest first, each with what
  changed ("3 added · 12 edited · templates changed").
- **Restore…** makes the project what it was in that snapshot. It's one step you can undo, and anything you
  changed since the last snapshot is kept in a snapshot of its own first, so nothing is lost.

Snapshots remember where card art is linked, not the art files themselves (they live outside the project).
If a restored snapshot links art that can't be found, Hammock lists the cards.

## Preferences

**Edit → Preferences…** (Ctrl+K) holds the settings that belong to you rather than to a project: how the
design canvas's artboard looks (outline or filled, and its colour), which way number boxes drag (up and down,
or left and right), which way a [card in 3D](cards-in-3d.md#a-card-in-your-hand) tips when you drag it up and down, and whether to
check for updates when Hammock starts. Artboard settings change only what you see while working, never how cards print.
