# Set gallery and PNG export

[← User guide](README.md)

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

## Exporting a set as PNG

**File → Export set as PNG…** turns every card of the selected set into a PNG file at print resolution, for a
printer, a playtest tool or Photoshop.

![The export window](images/export-png.png)

- **Folder**: where the files go. Files with the same names already there are **replaced**, so use a fresh
  folder if you want to keep an earlier export.
- **Resolution (ppi)**: 300 to start; anything from 36 to 2,400. The window shows each card's size in pixels.
- **Include the bleed**: on by default, since printers want it. Off gives the card at its trimmed size.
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

PDF output with CMYK colour, crop marks and sheets of several cards comes with the print phase.
