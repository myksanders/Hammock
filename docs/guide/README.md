# Hammock user guide

This guide is for people who use Hammock to make cards. It describes **Hammock 0.6.0**: everything built in
Phase 1 (projects, cards, fields, CSV, snapshots) and Phase 2 up to step 10 (templates, pictures, card art,
card data, the set gallery and PNG export), the designer's controls reworked after 0.5.0 (number boxes, the
colour picker, layer folders, the Card data panel, Show only when), plus installing and updating.

For how Hammock is built, see the [developer documentation](../README.md) instead.

| Page | What's in it |
|---|---|
| [Install and update](install-and-update.md) | Getting Hammock onto your computer and keeping it up to date |
| [Projects, sets and cards](projects-and-cards.md) | Making a project, fields, the card grid, CSV import and export, undo, saving, snapshots |
| [Designing templates](designing-templates.md) | The Design tab: tools, layers, shapes, the pen, colours and swatches, text frames and fonts |
| [Pictures and card art](pictures-and-card-art.md) | Placing frame pieces and icons, and linking each card's own art |
| [Cards that follow their data](card-data-and-rules.md) | The Card data panel, colour by field, Show only when, and variant rules |
| [Set gallery and PNG export](set-gallery-and-export.md) | Seeing the whole set, and exporting it as print-size PNG files |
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

- Find and replace. Phase 3 is under way: bold, italic
  and struck-through words (see [Designing templates](designing-templates.md#bold-and-italic-words-in-your-card-data)),
  frames of several paragraphs with shared paragraph styles (see
  [paragraphs](designing-templates.md#several-fields-in-one-frame-paragraphs)), symbols such as `{ATK}` (see
  [symbols](designing-templates.md#symbols-small-pictures-in-the-text)) and keywords with reminder text (see
  [keywords](designing-templates.md#keywords-and-reminder-text)) and text rules that style patterns (see
  [text rules](designing-templates.md#text-rules-styling-by-pattern)), typing words on the card (see
  [typing on the card](designing-templates.md#typing-a-cards-words-on-the-card)) and finding every card whose
  words don't fit (see [text that doesn't fit](set-gallery-and-export.md#text-that-doesnt-fit)) already work.
- Print PDF with CMYK, crop marks and sheets of cards. Until then, export PNG files.
- Choosing a different template per card type within one set. For now a set uses one template, and variant
  rules change its look per card.
- Signed installers. Windows and macOS warn the first time you open Hammock (see
  [Install and update](install-and-update.md)).
