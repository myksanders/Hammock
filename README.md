# Hammock

**Design a whole card game, not one card at a time.** Hammock is a desktop app for designing, managing and printing sets of cards for tabletop games.
Keep your cards in a table, draw the frame once, and Hammock draws every card from it.

![Ten cards in five designs: two spells, two full-art wonders, two units, two sagas and two sideways places](docs/images/cards.png)

*Ten cards of the example game that comes with Hammock, on its five starting layouts. Everything but the art was made in Hammock, and all of it is there to take apart.*

**[Download the latest version](https://github.com/myksanders/hammock/releases/latest)** for Windows, Mac (M1 or later) or Linux · [How to install it](docs/guide/install-and-update.md) ·
[Getting started](docs/guide/getting-started.md) · [What's new](docs/guide/whats-new.md)

> **Still in development.** Hammock is tested on all three systems and used most on Windows. The installers aren't signed yet, so Windows and macOS warn you the first
> time.

## Cards you can tilt

![Three cards swaying in the light: a rose window with foil lead, a snow globe with holographic stars, and a tortoise with a raised shell](docs/images/turning.gif)

*Hammock's own 3D view, three cards put side by side.*

Give any layer **foil**, **gloss** or **height**, and turn the card in your hand to see it catch the light. Save it as a picture or a GIF, or [export it as a 3D
object](docs/guide/cards-in-3d.md) for Blender and other 3D programs, with all its maps.

## What it does

### Your game, your fields
You decide what a card has: cost, faction, rules, anything. Type your cards in or [import a spreadsheet](docs/guide/projects-and-cards.md#importing-and-exporting-csv), and update them from it later.
There is no built-in idea of mana or rarity, so any game fits.

### Frames that follow the data
Draw [templates](docs/guide/designing-templates.md) on a canvas that feels like Illustrator: pen tool, symmetrical shapes, gradients, masks, blend modes, and pictures from PNG, SVG or PSD files. Then
let the data drive them. Fire cards turn red, only rare ones get a gem, and [each kind of card](docs/guide/templates-for-cards.md) has its own frame.

![The Design tab: a card on the canvas, with its layers, its data and its properties around it](docs/guide/images/design.png)

### Rules text that styles itself
[Keywords](docs/guide/designing-templates.md#keywords-and-reminder-text) go bold and bring their reminder text. `{R}` becomes your own symbol. Long text shrinks to fit, and Hammock tells you which cards still don't.
Click the words on a card to change them.

### Effects made of nodes
Shadows, bevels, faux foil, torn edges, studs, or as many stars as the card's number says. Use the [ready-made effects](docs/guide/looks-and-nodes.md) with a click, or open one up and rewire it. They stay live, and
every card gets its own.

![The recipe cards: small illustrations, each showing one ready-made effect](docs/guide/images/recipe-cards.png)

*The recipe cards: a printable deck that comes with Hammock. The front shows an effect, and the back shows how its nodes make it.*

### Ready for the printer
[Print at home](docs/guide/printing.md) on Letter or A4 with crop marks and card backs, or export a CMYK PDF/X-4 with bleed and your print shop's colour profile. Preflight looks for
trouble first: missing fonts, coarse pictures, too much ink. Playtest builds keep the exact version you printed. (The PDF passes Acrobat's checks; the first proof from a real
print shop is still to come.)

### Nothing gets lost
Everything can be undone, projects save themselves, and [snapshots](docs/guide/projects-and-cards.md#snapshots) take the whole game back to an earlier day. Your project is a folder of readable files that stays yours.

## Lately

| Version | What it brought |
|---|---|
| **0.23** | Real foil, gloss and height, a card to tilt in 3D, and export for 3D programs |
| **0.22** | Materials, effects that make many from one, and the recipe cards |
| **0.21** | New Project takes you from nothing to a set of cards; the example game |
| **0.20** | Five designed layouts to start from, and layouts of your own |

[Every version](docs/guide/whats-new.md)

## Next

- **Ready to print, foil included:** files for foil, white ink and gloss as card printers ask for them, smaller PDFs, and decks for Tabletop Simulator ([the plan for 0.24](docs/plans/print-files.md)).
- **Change it once:** borders, badges and effects shared by several templates ([the plan](docs/plans/shared-parts.md)).
- **Know your set:** how many of what, cost curves, and where the set strays from your plan.

The [roadmap](docs/roadmap.md) has the rest.

## More to read

| Page | What's in it |
|---|---|
| [User guide](docs/guide/README.md) | How to use every part of Hammock. Press F1 in the app for the same pages |
| [Vision](docs/vision.md) | What Hammock is, who it's for, and what it won't be |
| [Roadmap](docs/roadmap.md) | The phases, and what each must prove |
| [Architecture](docs/architecture.md) | How it's built, and the file format |
| [Decisions](docs/adr/README.md) | Every big decision, and why |

Hammock isn't open for contributions yet.
