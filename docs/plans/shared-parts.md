# Change it once: shared parts and shared looks

> Status: **proposed** for 0.25, 2026-12-27; files for the printer come first, in 0.24. Follows [a template for each kind of card](template-per-card-type.md), which left linked parts for later, and
> [the materials nodes](nodes-materials.md), which named linked looks as the next to plan.

## Goal
A game with units, spells and sagas has several frames that share a border, a cost badge and a title bar. Today each frame has its own copy, so changing the
badge means changing it five times, and forgetting one. After this, you change it once.

![The same cost badge and title bar on five frames. Changed once, all five follow](shared-parts.png)

*A sketch of the idea, not Hammock's own drawing.*

## Two things to share
| | What it is | Made from |
|---|---|---|
| **Shared part** | A piece of a frame, layers and all: a badge, a border, a title bar | Any selection: **Make Shared Part** |
| **Shared look** | An effect made of nodes: your gold bevel, your paper | Any layer's look: **Make Shared** in the node panel |

A part follows the card like any layer. The cost badge shows each card's own cost, hides when there is none, and takes its colour from the faction, because its field
links, Show only when, variant rules and looks come with it.

It isn't a [symbol](../guide/designing-templates.md#symbols-small-pictures-in-the-text): symbols go in text and look the same on every card.

## How it works
- **A Parts panel** lists the project's parts, each drawn with your card. Drag one onto a frame to place it. Below its name: *in 5 templates*.
- **Double-click a part to change it**, in isolation mode as for a group. The bar above the canvas says *Cost badge · changes 5 templates*, and the gallery follows as you
  work. One Undo takes it back everywhere.
- **Hammock finds the copies you already have.** When you make a part, it looks for the same layers in your other templates and offers: *4 more copies of this were found.
  Replace them too?* It shows which. A copy that has drifted is listed with what differs, and left alone unless you tick it.
- **A part takes the width it needs.** Drag its side and what reaches across it stretches, such as the bar. What sits at one end stays its size and keeps its distance, such
  as an ornament. That is how a title bar can be long on one frame and short on another.
- **Break Link** turns a placed part back into ordinary layers, as it looks now. Deleting a part does that everywhere it is used, so no card changes.
- **Starting layouts and copying between templates** bring the parts along.

## Decisions for the lead
- **A. What may differ from frame to frame?** *Proposed:* place, width and height, angle and opacity, and for each layer inside: hidden or not, its colours, and its finish. So the saga can
  have the same badge in purple, without foil. Shapes, fonts and text always come from the part. A changed colour is marked, with a button that puts it back.
  The other way allows nothing but the place, which is simpler, and means a second part for each variation.
- **B. Parts inside parts?** *Proposed: not yet.* A title bar that holds the cost badge would be handy, but it is hard to see what a change reaches. Real frames should
  ask for it first.
- **C. How does a part know what stretches?** *Proposed:* Hammock works it out, as it does when a starting layout meets another card size, and each layer has a switch for
  when it guesses wrong. Asking for every layer is exact and tedious.
- **D. Settings of a shared look?** *Proposed:* the same everywhere. It still adapts, as it reads each layer's own shape, colour and card. Anything that must differ becomes a look
  of its own with one click.

## Also in this batch
- **What your print test shows.** Known so far: on Letter, crop marks end 1.7 mm from the paper's edge, where many printers can't reach, and preflight doesn't warn about small
  text. The result sheet says how small is too small.
- **What you find in 0.23**: the strength of foil and raised paper, the three lightings, and the maps in your own 3D program.

Neither holds up the rest. What comes in time goes in.

## Order of work
1. **Parts in the project.** Placing, drawing, printing and exporting them. A new project format (21) with its migration, and an **ADR**. *Exit:* a badge on five frames gives the
   same pictures, to the byte, as five copies.
2. **Making and changing them:** the Parts panel, isolation, Break Link, undo.
3. **Finding copies**, tried on the example game and on frames that have drifted.
4. **What differs and what stretches** (decisions A and C).
5. **Shared looks.**
6. The print and foil fixes, the guide, and the example game's own frames on shared parts.

Parts are filled in before anything else sees the template, as paragraph styles are now, so drawing, print, looks, finishes, 3D and preflight need no change of their own.

## Watch out for
- **Rules that aim at a layer in a part** belong to the part, not the frame. When a part is made from layers that a frame's rule changes, the rule comes along; if it also changes
  other layers, it is split.
- **Preflight** must name the part once, not once for each frame.
- **Older Hammocks** can't open a project saved in this version, as with every new format.

## Not in this batch
Parts shared between projects, parts inside parts, parts with their own settings to fill in, looks on a whole card.

## After this
*Proposed* for 0.26: **Know your set.** Hammock has every card's data and shows none of it as a whole. Cost curves, how many of each type and rarity, which cards use a keyword,
and targets ("6 commons per faction") with what's missing. Click a bar to see its cards. It is Phase 6 of the [roadmap](../roadmap.md), and depends on nothing here.

The other candidates: foil and varnish plates (waits for a print shop's specification), pictures and decks for Tabletop Simulator, and before and after pictures of a card between
snapshots.
