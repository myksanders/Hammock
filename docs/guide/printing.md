# Printing: print setups and PDF

[← Hammock guide](README.md)

**File → Print Setup…** (Ctrl+P) lays your cards out on paper and exports a PDF ready to print at home or send to a
print shop. **File → Export PDF…** opens the same window.

![The Print Setup window](images/print-setup.png)

The preview on the left shows each sheet as it will print; the arrows under it page through the sheets, with the
backs after their fronts. Under the preview, a line says how many cards fit on a sheet, how many cards print and on
how many sheets, and anything in the way.

## Print setups

A **print setup** is everything about how cards go on paper: the paper, margins, how cards sit on the sheet, crop
marks, bleed, backs, colour and which cards. A project can keep as many as you like: one for playtesting at home,
one for the print shop.

Hammock comes with three **starting setups**:

- **Home US Letter** and **Home A4**: nine poker-size cards a page, touching, with crop marks.
- **One card per page**: each card on its own page, the size of the card and its bleed. Some print shops ask for this.

Starting setups can't be changed. **Copy** makes your own from the one showing; **Rename…** and **Delete** work on
your own. Every change is saved with the project and can be undone like any edit.

## The settings

Type lengths with their unit (`5 mm`, `0.25 in`, `12 pt`); a number alone means millimetres. A setting changes when
you leave its box. If something doesn't read, a red line at the bottom says which setting, and nothing changes.

- **Paper**: a standard size, **Custom size** (type the width and height), or **One card per page**. Portrait or
  landscape beside it.
- **Margins**: the space at the paper's edges where no cards go. Home printers can't print to the edge: 5 mm is safe.
- **Across** and **Down**: how many cards. Leave them empty for as many as fit. The cards are centred inside the
  margins.
- **Touching, sharing cuts** or **Apart, with a gap**: touching cards are cut along shared lines, so there are fewer
  cuts; the bleed shows only around the outside. Apart, each card gets as much of its bleed as half the gap leaves
  room for, so neighbours never print on each other.
- **Bleed**: how much bleed prints around each card. Leave it empty to use each template's own.
- **Crop marks**: short lines outside the cards at every cut. **Distance from the cut** is measured from the card's
  edge, but marks always stay clear of the bleed, so they never print on a card: with a 3 mm bleed, a mark set 1 mm
  from the cut starts 3 mm out.
- **Backs**: whether card backs print (a back is designed in the Design tab, see
  [Card backs](designing-templates.md#card-backs)):
  - **On the next page**: a sheet of backs after each sheet of fronts, the same way round. Glue or sleeve them.
  - **Both sides, flip on long edge** / **short edge**: for printing on both sides of the paper. The backs are
    mirrored so each lands behind its own front once the paper is turned over. Choose the one your printer's
    two-sided setting uses.
  - **Nudge backs**: if your printer puts the backs a little off, move them by what you measured (up to 50 mm;
    negative moves left or up).
- **Colour**: **RGB (no profile)** for home printers. For a print shop, **Add profile…** and choose the CMYK colour
  profile (.icc) they gave you; it's copied into the project. The PDF is then CMYK, PDF/X-4, with the profile
  embedded, as print shops expect. Pure black text prints in black ink only.
- **Most ink (%)**, shown once a profile is chosen: the most ink your print shop allows in one place, with the four inks added up. Ask
  them; most allow about 300 on coated card. [Preflight](#preflight) warns above it. Leave it empty for no check.
- **Pictures at (ppi)**: the resolution pictures are embedded at. 300 suits most printing.
- **Which cards**: tick the sets to print (none ticked prints every set). **Only cards where…** narrows it to the
  cards meeting conditions you choose, in the same window as a layer's Show only when (for example *Status is not
  Cut*). **Copies from** a number field prints each card as many times as that field says: an empty field prints
  once, 0 none.
- **Slug line**: a small line under the cards naming the project, the setup, the sheet and the date. Left off
  when the paper has no room for it.

### Sideways cards

A [sideways card](templates-for-cards.md#sideways-cards) is turned a quarter turn on the sheet, so it shares the grid and the cuts with
the upright cards. A sideways back is turned too, so its top is on the same edge as the front's; an upright back stays upright, like
the rest of the deck's. With **One card per page**, every page is upright.

## Preflight

Under the preview, **Preflight** checks every card the setup prints and lists what would print wrong:

- a font that isn't installed or in the project (a stand-in prints);
- text that doesn't fit its frame, or names a symbol the project doesn't have;
- a picture or a card's art that's missing (a placeholder prints);
- a picture or art below the setup's resolution, with the resolution it would print at;
- text reaching outside the safe area, where the cut may take it;
- an art frame that ends between the safe area and the trim, so a cut that strays shows its edge (art that bleeds
  off the card, or stays inside the safe area, is fine).
- a look (a glow, a bevel) too big to draw at the setup's resolution, with the resolution its soft parts print at
  instead. This only happens at very high resolutions: a look as big as a card prints at up to about 1,000 ppi.
- an outline thinner than 0.25 pt, which may not print;
- with a profile, a colour that takes more ink than the setup's **Most ink**, with how much it takes. Too much ink smears, or the shop refuses
  the file. It is nearly always a colour typed in CMYK, such as a rich black: lower the inks under the black. The colours of shapes, outlines, text,
  shadows and fills are checked one by one. Pictures aren't, because the profile keeps them within its own limit; nor is the ink that adds up where
  see-through or blended layers lie over each other.

Problems that come from a template, like a font or a picture, are listed once with how many cards they affect.
Problems of one card's own data are listed per card. **Show** closes Print Setup and opens the card in the Design
tab with the layer selected, front or back. With a CMYK profile, a note (not a problem) says the pictures will be
converted, and another how many layers blend with others, as inks mix differently from light: check them with Proof Colours.

A note also names any look that will take long to draw when exporting (20 seconds or more for the whole PDF), with
about how long and how many times it's drawn. A look that's the same on every card is drawn once, however many cards
and copies print; one that changes from card to card (noise, or a setting wired to a card field) is drawn once for
each card. The time is measured on your computer, so it's a guide.

## Proof colours

Screens show brighter colours than ink can print: vivid greens, blues and oranges come out duller on paper. To see
your cards as a print shop's profile will print them, choose **View > Proof Colours** and the profile (profiles you've
added in Print Setup are listed). The canvas, the gallery and card windows then show the printed colours, including
your pictures, and **Proof:** with the profile's name appears beside the project's name. Choose **Off (screen
colours)** to go back.

![The same card without proofing (left) and proofed for coated paper (right): the bright greens print duller.](images/soft-proof.png)

Proofing only changes what you see: your colours aren't changed, and exports and the PDF are the same either way. It
follows the PDF's own rules, so CMYK colours you typed show as those inks print, and pure black shows as black ink.
Layers with a blend mode are mixed ink by ink, as the PDF mixes them.

## Exporting the PDF

If preflight found problems, **Export PDF…** first asks whether to export anyway. Then it asks where to save, then writes the sheets one at a time, showing its progress. **Stop** cancels it,
and nothing is left half-written. When it's done, a line says what was saved, and names any card drawn with a
placeholder picture, a stand-in font or an unknown symbol, as PNG export does.

When printing at home, print at **actual size** (100%, not "fit to page"), or the cards come out smaller than
designed.

## Playtest builds

When you print cards to play with, **Playtest build…** (beside Export PDF) does two things at once:

1. It takes a snapshot named for the build (it suggests *Playtest 1*, *Playtest 2* and so on), so
   **Project > Snapshot history…** keeps exactly the cards you printed. After a game, you can look back at, or restore, the
   version your players saw.
2. It exports the PDF with the build's name in the slug line in place of the setup's, so every printed sheet says
   which build it is.

If nothing has changed since the last snapshot, no new one is taken: the build matches that snapshot. Preflight's
question comes first, as for Export PDF.

