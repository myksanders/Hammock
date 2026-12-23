# Looks and the node panel

[← User guide](README.md)

> **Work in progress.** This page describes looks as they stand in Phase 5: they are drawn on the card, in exports
> and in print, and the first built-in effect is **Drop shadow**. More nodes and effects come in the next steps.

A layer's **look** is how its picture is changed before it lands on the card: a shadow behind it, a glow, a bevel,
its colours adjusted. Hammock builds a look from small steps called **nodes**, wired together in the **node panel**
under the canvas, as in Blender or Houdini.

![The node panel under the canvas, showing a drop shadow](images/node-panel.png)

## Opening the node panel

- **View > Node Editor** (Ctrl+Alt+N) shows or hides the panel under the canvas. Hammock remembers your choice.
- Or right-click a layer in the Layers panel and choose **Edit look…**.
- Drag the bar between the canvas and the panel to make it taller or shorter.

The panel shows the look of the **one layer** selected on the canvas. With no layer, or several, it says so. A layer
without a look offers **Add look**, which starts one: the layer comes in on the left (**Layer**) and goes out on the
right (**Look**), wired straight through, so nothing changes until you add nodes between them.

## Nodes and wires

Each node has a title, **inputs** on its left and **outputs** on its right. A wire carries a value from an output
to an input. The colour of a port says what it carries:

| Colour | Carries |
|---|---|
| Yellow | A picture |
| Grey | A number |
| Blue | A length (mm, pt or in) |
| Pink | A colour |
| Orange | Yes or no |
| Purple | Text |

- **Drag from a port** to another to wire them. Only ports that fit join; the wire snaps to them.
- **Drag from an input that has a wire** to pick the wire up: drop it on another input, or let go in empty space to
  remove it. An input can have one wire; wiring it again replaces the old one.
- A wire carrying a value shows it at its middle, worked out for the card chosen in **Preview with**. A picture wire
  shows a small picture of the layer as it is at that point, on a checkerboard where it is see-through. Spread the
  nodes apart if a wire is too short for its picture.
- An input with no wire uses the node's own value, shown on the node. Change it in the side panel.

## Adding, choosing and changing nodes

- **Shift+A**, a right-click in the panel, or the **+** button opens **Add node** at the pointer. Type to search,
  use the arrow keys, and press Enter (or double-click) to add.
- **Click** a node to choose it; **Shift+click** adds to the choice, **Ctrl+click** adds or takes away. Drag across
  empty space to choose all the nodes in a box.
- **Drag** chosen nodes to move them; Esc while dragging puts them back.
- The **side panel** on the right shows the chosen node: its name (type to rename it), **Muted**, and its settings.
  A setting with a wire shows where its value comes from.
- A **muted** node is faded and passes its picture straight through, so you can compare the look with and without
  it.
- A node with a problem (a card field that's gone, a wire of the wrong kind) is outlined in red with a **!**; the
  side panel says what's wrong. It passes its picture through until it's fixed, so the card is never blank.

## Groups

A **group** packs several nodes into one, with a ▸ after its name. Hammock's ready-made effects, such as
**Drop shadow**, are groups you can open and change.

- **Ctrl+G** groups the chosen nodes; **Ctrl+Shift+G** ungroups.
- **Tab** or a double-click opens a group to work inside it; **Tab** again steps back out. The bar at the top of
  the panel shows where you are (the layer, then each group); click a name to go back to it.

## Adding a drop shadow

1. Select the layer, and choose **Edit look…** in its layer menu (or press Ctrl+Alt+N).
2. If it has no look yet, choose **Add look**: you get a **Layer** node wired straight to **Look**.
3. Press Shift+A, type *shadow*, and choose **Drop shadow** (under *Effects*).
4. Wire **Layer → Picture** into the Drop shadow's **Picture**, and its **Picture** out into **Look**.

The shadow shows on the card at once. Double-click the Drop shadow to open it and change how far it falls
(**Offset**), how soft it is (**Blur**), and its colour and strength (**Fill**). A colour can be one of your swatches.

## How looks print

On screen and in PNG exports a look is drawn in pixels, like everything else. In the print PDF Hammock keeps as much
as it can sharp:

- The layer itself stays as it was (sharp text and shapes) and the shadow is printed under it as a soft picture, made
  at the print setup's **picture resolution**.
- A shadow or glow in one colour prints in exactly that colour's inks: a shadow in 0 0 0 100 is black ink only, a
  swatch in CMYK keeps its numbers. Other soft parts go through the print profile like photos.
- A look that changes the layer itself (blurring it, say) prints the whole layer as a picture.

Soft proof (View > Soft Proof) shows a look's colours as the print profile will print them.

## Recipes: keeping and sharing looks

A **recipe** is a set of nodes you keep, to use again in any project or to give to someone else. The **Recipes**
menu at the top of the node panel has three commands:

- **Save Selection as Recipe…** keeps the chosen nodes (or the chosen group) in **your recipes**, under a name you
  give. Your recipes appear in **Add node** (Shift+A) under **My recipes**, in every project. A recipe is added as a
  group, so you can open it and change it; changing it never changes the saved recipe.
- **Share Selection as File…** writes the chosen nodes to a `.hammock-recipe` file you can send to anyone.
- **Bring In Recipe File…** opens a recipe someone sent you. Hammock keeps it with your recipes and adds it to the
  look you're working on.

A recipe's colours and card fields find their way in a new project **by name**: a recipe that used your swatch
**Ink** uses the other project's swatch called Ink, or, if there is none, the same colour as a plain colour. A node
that read a card field called **Power** reads the field called Power, or, if there is none, asks you to choose one.

To remove a recipe, click the **✕** beside it in Add node. Looks that already use it keep their copy. Your
recipes are files in a **recipes** folder in Hammock's settings folder (on Windows, `%APPDATA%\Hammock\recipes`), so
you can back them up or copy them to another computer.

A recipe file from a newer Hammock asks you to update; a damaged file, or one that isn't a recipe, is refused with a
message, and nothing is changed.

## Keys in the node panel

When the node panel has the focus (click in it), keys act on nodes, not on the canvas:

| Keys | Does |
|---|---|
| Shift+A | Add node |
| Delete, Backspace or X | Delete the chosen nodes |
| Shift+D | Duplicate the chosen nodes |
| Ctrl+G / Ctrl+Shift+G | Group / ungroup |
| Tab | Open the chosen group, or step back out |
| M | Mute or unmute the chosen nodes |
| Ctrl+A | Choose every node |
| Home | Show every node |
| Esc | Choose nothing |
| Scroll | Zoom at the pointer |
| Middle-drag, Space+drag or Alt+drag | Pan |

Every change in the node panel can be undone with Ctrl+Z, like any other.
