# Hammock user guide

This guide is for people who use Hammock to make cards. It describes **Hammock 0.9.0**: Phase 1 (projects,
cards, fields, CSV, snapshots), Phase 2 (templates, pictures, card art, card data, variant rules, the set
gallery and PNG export) and Phase 3, rich card text:
[bold and italic words](designing-templates.md#bold-and-italic-words-in-your-card-data),
[paragraphs and paragraph styles](designing-templates.md#several-fields-in-one-frame-paragraphs),
[symbols](designing-templates.md#symbols-small-pictures-in-the-text),
[keywords with reminder text](designing-templates.md#keywords-and-reminder-text),
[text rules](designing-templates.md#text-rules-styling-by-pattern),
[typing on the card](designing-templates.md#typing-a-cards-words-on-the-card),
[text that doesn't fit](set-gallery-and-export.md#text-that-doesnt-fit) and
[Find and Replace](projects-and-cards.md#find-and-replace). It also covers installing and updating.

For how Hammock is built, see the [developer documentation](../README.md) instead.

| Page | What's in it |
|---|---|
| [Install and update](install-and-update.md) | Getting Hammock onto your computer and keeping it up to date |
| [Projects, sets and cards](projects-and-cards.md) | Making a project, fields, the card grid, Find and Replace, CSV import and export, undo, saving, snapshots |
| [Designing templates](designing-templates.md) | The Design tab: tools, layers, shapes, the pen, colours and swatches, text frames and fonts |
| [Pictures and card art](pictures-and-card-art.md) | Placing frame pieces and icons, and linking each card's own art |
| [Cards that follow their data](card-data-and-rules.md) | The Card data panel, colour by field, Show only when, and variant rules |
| [Set gallery and PNG export](set-gallery-and-export.md) | Seeing the whole set, and exporting it as print-size PNG files |
| [Looks and the node panel](looks-and-nodes.md) | Building a layer's look from nodes, under the canvas (work in progress) |
| [Printing](printing.md) | Print setups: cards on paper, crop marks, backs, CMYK for print shops, and Export PDF |
| [Keyboard shortcuts](shortcuts.md) | Every shortcut in one place |

## The ideas in one minute

- A **project** is a folder on your computer. It holds your game: its fields, sets, cards, templates,
  swatches, pictures and fonts. Hammock saves it by itself as you work; there is no Save command.
- **Fields** are the columns of your card data (Name, Cost, Type…). You define them for your game.
- A **set** is a group of cards with one card size, such as "Core set".
- A **template** is the design of a card: frames, panels, text and art, laid out like an Illustrator artboard.
  Each set uses one template, and every card in the set is drawn from it with its own data.
- **Card art** is linked from a folder outside the project, not copied in, so your art stays where you keep it.
- **Card data** (colour by field, Show only when) and **variant rules** make the template change per card: a red
  frame for fire cards, a gem only on rare ones.
- **Snapshots** are named checkpoints you can go back to. **Undo** covers everything you do in a session.

## What isn't there yet

Hammock is young. These come in later phases (see the [roadmap](../roadmap.md)):

- Choosing a different template per card type within one set. For now a set uses one template, and variant
  rules change its look per card.
- Signed installers. Windows and macOS warn the first time you open Hammock (see
  [Install and update](install-and-update.md)).
