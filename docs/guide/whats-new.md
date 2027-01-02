# What's new

[← Hammock guide](README.md)

What each version brought, newest first. Projects from older versions open in newer ones; once saved, they no longer open in
the older one.

## 0.24: card sizes, and ready to print

- **[Changing the card size changes the cards](card-sizes.md)**: before, only the set's label changed. Your design is scaled to fit, or kept at its size, and you pick from pictures
  of your own card. One undo takes it back.
- **[The size is in sight](card-sizes.md#changing-the-size)** above the canvas in Design. Click it to change it.
- **[More sizes](card-sizes.md#the-sizes)**: Euro, square, mini square and jumbo, and your own size when you make a project.
- **[Large cards beside ordinary ones](card-sizes.md#large-cards-beside-ordinary-ones)**: a template can have a size of its own.

## 0.23: foil, gloss and height, and cards in 3D

- **[Card in 3D](cards-in-3d.md)** (Ctrl+3): the card you're on, to turn in your hand. Foil mirrors the light, holographic foil runs through its colours, gloss shines and
  raised parts stand up. Three lightings, and a light you can move. It follows what you change in Cards and Design.
- **[Save picture and Save turning card](cards-in-3d.md#saving-a-picture)**, from that window: up to 4K, see-through if you like, or a GIF of the card turning, to show off your game.
- **[Real finishes](finishes.md)**: foil, gloss and raised, from three buttons in the new **Finish** panel or from nodes. Layers above cover foil, unless you let it through.
- **[Your project's foil](finishes.md#the-projects-foil)**: silver, gold, a colour of your own, or holographic with sparkle, rays or cracked ice.
- **[View > Finish](finishes.md#seeing-one-finish-alone)** shows the foil, gloss or height alone in grey, as Photoshop shows a channel.
- **[Foil on rare cards only](finishes.md#foil-on-some-cards-only)**, with a variant rule.
- **[Export for 3D](cards-in-3d.md)**: cards as real objects for Blender and other 3D programs, at their real size, with foil that mirrors and parts that stand up. Or
  as maps, for a material of your own.
- **[Three new ready-made effects](looks-and-nodes.md#real-foil-and-height)**: foil edge, foil sparkle and raised, each with a recipe card.
- **Composite** has a new choice, **In front, inside**: it clips one picture to another, like a clipping mask.
- **Fixed:** an edge that is almost level or upright had small steps in it after Grow or Shrink, and so in Outline and Inner outline. It is
  smooth now, and so is the light on Bevel, Emboss and Faux foil. Cards you already have change by less than a pixel.

## 0.22: materials, and many from one

- **[Six effects that make many from one](looks-and-nodes.md#making-many)**: studs, sunburst, scatter, count, rough edge and dashes. They stay sharp
  shapes in print.
- **[As many stars as the card says](looks-and-nodes.md#as-many-as-the-card-says)**: wire a number field into Count, and each card shows its own.
- **[Six new ready-made effects](looks-and-nodes.md#materials)**: faux foil in gold, silver or rainbow, halftone, worn ink, letterpress, brushed metal
  and cloth. They are worked out, not photographed, so they fit any size and add nothing to your files.
- **[Recipe cards](looks-and-nodes.md#the-recipe-cards)**: a printable card for every ready-made effect. The front shows it, the back shows how its nodes
  make it. **Help > Recipe Cards** opens your own copy to take apart.
- **[New nodes](looks-and-nodes.md#the-nodes)**: Picture file, Card art, Warp, Transform, Pattern, Streak blur and Map range. Noise makes paper fibres
  and scratches, gradients take as many colours as you like, and Blend has every mode that layers have.
- **[Points and copies](looks-and-nodes.md#points-and-copies)**: say where, along an edge, round a circle, in a grid or scattered, and what goes there.
  New shapes to copy, and nodes to turn, tear and dash them.
- **[Copy, cut and paste nodes](looks-and-nodes.md#copying-nodes-and-looks)** (Ctrl+C, X, V) between layers, groups and templates.
- **Fixed:** an inner shadow moved far was cut off in a straight line. Light art with holes in it no longer prints with grey specks along its edges.
  The small pictures on the wires were wrong for a layer inside a group with a look of its own.

## 0.21.1

- **Preview with** opens the template of the card you choose. It used to draw that card's words on the template that was open. To do that on
  purpose, press the [lock beside it](templates-for-cards.md#going-from-a-card-to-its-template).

## 0.21: from nothing to cards

- **[New Project](getting-started.md)** now leads to a set of cards, with one drawn beside every page. Start from a spreadsheet, from an
  idea, or from an example game. Nothing is saved until the end.
- **The example game**: ten finished cards with their art, on five frames, to take apart.
- **A folder is suggested** for each new project, in your documents. You can still choose another.
- **Frames in several colours.** When a [starting layout](starting-layouts.md#what-fills-it) takes its colour from one of your fields, each choice gets a
  swatch, with a fitting colour for words like Fire or Forest.
- **[US poker](projects-and-cards.md#sets)**, 2.5 × 3.5 in, among the card sizes, with the bleed American card printers ask for.
- **[Too much ink](printing.md#preflight)** is one of the things preflight finds before you send a PDF to a print shop.

## 0.20: starting layouts

- **[Five designed layouts](starting-layouts.md)** to begin a template from: Classic, Full art, Unit, Saga and Sideways. **+** in the
  Templates panel opens a gallery that draws each one with your own card.
- **[It fits your game](starting-layouts.md#what-fills-it).** Hammock matches the layout to your fields and shows you how; change any match and the
  picture follows. Parts you have no field for are left out, and other card sizes are scaled to fit.
- **[Save a template as a layout of your own](starting-layouts.md#keeping-your-own)**, to use in any project or
  [share as a file](starting-layouts.md#sharing-layouts).

## 0.19: mirror mode

- **[Mirror mode](designing-templates.md#symmetrical-shapes)** (Shift+M). Draw one side of a shape and the other appears as you go. It
  stays symmetrical when you edit it later, from either side. Left–right, top–bottom, or all four corners of a frame at once.
- **[Reflect](designing-templates.md#reflecting)**: flip layers in place, or copy them reflected to the other side of the card.

## 0.18: a template for each kind of card, and the guide in Hammock

- **[A template for each kind of card](templates-for-cards.md).** Units, spells and sagas in one set can each have their own frame.
  **Used for…** under the templates list chooses them by a field such as Type, with exceptions for cards like legendaries. It takes the
  place of Use for this set.
- **Design follows the card.** Select a card and Design opens it on its own template; right-click it for **Open in Design**.
- **Start a template from another**, with **Duplicate** or the choice in **New template**.
- **[Copy, cut and paste layers](templates-for-cards.md#making-the-next-template-from-one-you-have)** (Ctrl+C, Ctrl+X, Ctrl+V), within a
  template or into another, with their looks, fields and conditions.
- **[Sideways cards](templates-for-cards.md#sideways-cards)**, turned to fit among the upright ones [in print](printing.md#sideways-cards).
- **The guide is in Hammock.** Help opens it, **F1** opens it at whatever the pointer is on, and it has a search. It works
  without the internet and stays open beside your work.
- New pages: [Getting started](getting-started.md) and this one.
- **Help → Show Crash Log…** opens the folder with Hammock's crash record, to send along when something goes wrong.

## 0.17: outlines, blending, pixel art and the pen

- **[Outlines on text](designing-templates.md#fill-and-outline)**, sharp in print, with a colour that can come from a card field.
- **[Blend modes](designing-templates.md#properties)** on every layer, group and folder: the sixteen Illustrator has.
- **[Pixel art](pictures-and-card-art.md#pixel-art)** scaling, which keeps pixels crisp on screen and in print.
- **[Outline and Inner outline](looks-and-nodes.md#ready-made-effects)** effects, which follow the edge of cut-out art.
- **[The pen works as Illustrator's does](designing-templates.md#the-pen-and-direct-selection).** It shows the next curve before you
  click, undoes point by point, and edits rectangles and ellipses directly. **Add point**, **Remove point**, **Anchor point** and
  **Scissors** sit under it, and picked points have their own section in Properties.
- **Delete** now takes a picked point out with its lines, which opens the path. **Remove point** (−) keeps it whole.
- **[Proof Colours](printing.md#proof-colours)** mixes blended layers ink by ink, as the PDF does.
- The [shared light](looks-and-nodes.md#light-bevels-and-the-shared-light) is marked with a sun, and says how many other layers use it.

## 0.16: a faster canvas and friendlier nodes

- Heavy effects no longer hold up the canvas: they show a rough version while you drag, then sharpen.
- Nodes are [coloured by what they're for](looks-and-nodes.md#reading-a-node), show how long they take to draw, and explain
  themselves with a **?**. Add node suggests what usually comes next.
- The **Layer** node gives a layer's own colour, font and size, so a look can follow them.
- The Keywords panel lists words [found in your cards](designing-templates.md#keywords-and-reminder-text) that look like keywords.

## 0.15: the classic effects, ready-made

- [Shadows, glows, bevels and overlays](looks-and-nodes.md#ready-made-effects), each with its settings in one place.
- Shadows and bevels follow the project's one shared light, and saved effects keep their settings.

## 0.14: every kind of node

- [Nodes](looks-and-nodes.md#the-nodes) for masks, noise, light, curves and levels, for shapes that stay sharp in print, and for
  colours that change card by card.

## 0.13: looks and the node panel

- A layer's [look](looks-and-nodes.md) is built from nodes, starting with a drop shadow.
- [Recipes](looks-and-nodes.md#recipes-keeping-and-sharing-looks) keep a look for other projects, or share it as a file.

## 0.12: print your cards

- [Print Setup](printing.md) lays cards out on paper, with crop marks, bleed and CMYK for print shops, and exports a PDF.
- [Card backs](designing-templates.md#card-backs), [preflight](printing.md#preflight), [proof colours](printing.md#proof-colours) and
  [playtest builds](printing.md#playtest-builds).

## 0.11: a canvas that works like Illustrator

- [Isolation mode](designing-templates.md#working-inside-a-group-isolation-mode),
  [rulers and guides](designing-templates.md#rulers-and-guides), smart snapping and the
  [Gradient tool](designing-templates.md#the-gradient-tool).
- [Create Outlines](designing-templates.md#lettering-create-outlines) turns lettering into shapes.

## 0.10: paragraphs and bullets

- Each line of a card's text is [a paragraph, and a line starting with a dash is a bullet](designing-templates.md#paragraphs-and-bullets-in-your-card-data).
- The reference point in Properties, as in Illustrator's Transform panel.
