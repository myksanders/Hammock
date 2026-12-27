# Set gallery and PNG export

[← Hammock guide](README.md)

## The set gallery

The **Cards** tab has a **Set gallery** between the card grid and the card's details: every card of the set,
drawn small with its own data, art and rules.

![The set gallery](images/set-gallery.png)

- It shows the same cards as the grid, in the same order, so **Find cards** and sorting apply to it too.
- Click a thumbnail to select its card in the grid and the details panel, and the other way round.
- The slider at the top sets the thumbnail size.
- Edits redraw only the cards they change, and those come first, so you see the result at once even while a
  big set is still being drawn. Change a swatch or a template and watch the set update.
- If the set has no template yet, the gallery says so. Make one in Design and use it for the set.

Each thumbnail takes some memory (roughly 150 MB for 300 cards at the starting size), which is fine for sets
of a few hundred cards.

## Showing a card large and editing its words

**Double-click** a thumbnail (or press **Enter** on the chosen one) to open the card large in a window of its own.

![A card shown large, its rules being typed](images/card-window.png)

- **Double-click** the card's text to change it, the same way as on the Design canvas (see
  [Typing a card's words on the card](designing-templates.md#typing-a-cards-words-on-the-card)): the card
  redraws as you type, **Ctrl+Enter** or clicking away finishes, **Esc** cancels.
- **View in 3D** shows it as [a real card to turn in the light](cards-in-3d.md).
- **Previous** and **Next**, or the left and right arrow keys, step through the cards in the gallery's order.
- **Close** or **Esc** closes the window.

## Text that doesn't fit

Hammock checks every card of the project for words that don't fit their frame, and keeps checking as you edit.
A card with such words gets a red mark at the start of its row in the card grid and on its thumbnail.

![The Problems list](images/problems-list.png)

When any card has words that don't fit, a red warning sign with the number of such cards appears at the top of
the card list, beside its card count. Click it to list them all, from every set, with the frames concerned. Choose one to show that card: Hammock opens
its set, clears **Find cards** if that was hiding it, and selects it. Then shorten the words, double-click the
thumbnail to edit them on the card, or give the frame more room in Design. The mark goes away as soon as the
words fit.

## Exporting a set as PNG

**File → Export set as PNG…** turns every card of the selected set into a PNG file at print resolution, for a
printer, a playtest tool or Photoshop.

![The export window](images/export-png.png)

- **Folder**: where the files go. Files with the same names already there are **replaced**, so use a fresh
  folder if you want to keep an earlier export.
- **Resolution (ppi)**: 300 to start; anything from 36 to 2,400. The window shows each card's size in pixels, and both sizes
  when the set has upright and sideways cards.
- **Include the bleed**: on by default, since printers want it. Off gives the card at its trimmed size.
- **Card backs too**: shown when the set's templates have a back (see [Card backs](designing-templates.md#card-backs)). Each card gets a
  second picture of its back, named after the front with " back": `Goblin.png` and `Goblin back.png`.
- **Show foil, gloss and height**: shown when your cards have [finishes](finishes.md). Turn it on for pictures to show, with the sheen as on screen.
  Leave it off for pictures to print: they are the ink alone.
- **File names**: a pattern with fields in braces, such as `{Name}` or `{Set} – {Name}`. `.png` is added.
  Characters a file name can't hold become `_`; two cards with the same name become `Name` and `Name (2)`; a
  card with an empty name is named by its place in the set (`001`, `002`…).

**Export** draws the cards one at a time in the background and shows its progress. You can stop it; files
already written are kept.

Each PNG carries its resolution, so Photoshop's **Image Size** shows the card at its print size.

When it finishes, Hammock says how many cards it wrote and names any cards that weren't quite right:

- drawn with a **placeholder** because a picture or card art was missing or unreadable,
- drawn with a **stand-in font** because a font wasn't installed or in the project,
- not written because their set has no template.

For sheets of cards on paper, crop marks and CMYK, use [Print Setup](printing.md) instead.
