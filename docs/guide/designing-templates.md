# Designing templates

[← User guide](README.md)

The **Design** tab, next to Cards at the top, is where you draw a set's card. It works like an Illustrator
artboard: you draw layers on the card, and every card of the set is drawn from that design with its own data.

![The Design tab](images/design.png)

## Templates

The **Templates** panel (top left) lists the project's templates.

- **+** makes a new template. **Rename…** and **Delete…** (under the list, or right-click a template) do
  what they say.
- **Use for this set** makes the selected template the one the current set's cards are drawn with. The
  set's template is marked with an icon. (Choose the set on the Cards tab first.)
- **Preview with** (above the canvas) picks which card's data the canvas shows while you design. Switch it to
  check a design against short and long names, different types, and so on.

The canvas shows three edges: the **bleed** (the artboard's outer edge, which is trimmed off), the **trim**
(the card's real edge) and the dashed **safe area** (keep text inside it). Edit → Preferences sets whether
the artboard is drawn as an outline or filled, and in which colour.

## Moving around

- Scroll to move up and down; Shift+scroll moves sideways.
- Ctrl+scroll (or Alt+scroll) zooms where the pointer is; Ctrl++ and Ctrl+- zoom in steps.
- Hold **Space** and drag, or drag with the middle mouse button, to pan.
- **Ctrl+0**, or the last tool button, fits the card in the window.

## Tools

The tool strip on the left of the canvas, top to bottom:

| Tool | Key | What it does |
|---|---|---|
| Selection | V | Select, move, resize and turn layers |
| Direct selection | A | Move a path's anchors and handles; move a card's art inside its frame |
| Pen | P | Draw paths |
| Rectangle | M | Drag to draw a rectangle |
| Ellipse | L | Drag to draw an ellipse |
| Card art frame | F | Drag to draw the box each card's art appears in |
| Text frame | T | Drag to draw a text box |
| Place | Ctrl+Shift+P | Put a picture or SVG drawing on the card ([Pictures and card art](pictures-and-card-art.md)) |

While drawing or resizing, **Shift** keeps squares, circles and proportions, and **Alt** works from the centre.

### Selecting and arranging

- Click a layer to select it; **Shift-click** adds or removes layers; drag on empty canvas to select with a
  box. Ctrl+A selects all.
- Drag the square handles to resize. Just **outside a corner**, the pointer turns the selection (Shift: in
  15° steps).
- Arrow keys nudge by 1 pt, Shift+arrow by 10 pt. Esc cancels a drag in progress.
- Moving layers snaps to the card's edges, bleed, safe area and centre lines, and to other layers.
- Bring forward Ctrl+], send backward Ctrl+[, add Shift for all the way to the front or back.
- **Group** Ctrl+G, **Ungroup** Ctrl+Shift+G.
- **Make clipping mask** Ctrl+7: select a shape on top of what it should clip; the top shape becomes the mask.
  **Release clipping mask** Ctrl+Alt+7.
- Delete or Backspace removes the selection.

### The pen and direct selection

- With the **Pen**, click to add corner points; press and drag to add a smooth point with handles. Click the
  first point to close the shape. **Enter** or **Esc** finishes an open path.
- With a path selected, the pen clicks on a line to add a point, or on a point to delete it.
- **Direct selection** drags single anchors and handles. Dragging one handle of a smooth point moves its
  partner too; hold **Alt** to move it on its own.

## Panels on the right

### Layers

The **Layers** panel (left, under Templates) lists the template's layers, top layer first. The eye shows or
hides a layer, the lock stops it being selected on the canvas. Rename a layer in the Name box of the
Properties panel. Good layer
names pay off later: variant rules and bindings refer to layers by name.

### Properties

Name, position (X, Y), size (W, H), angle and opacity of the selected layer, in millimetres. You can type
other units, such as `0.25in` or `12pt`, and Hammock converts them.

### Fill and outline

- **Fill**: none, a colour, a linear gradient or a radial gradient. Gradients have an angle and colour stops
  you can add and remove.
- **Outline**: colour, width, dashes (for example `3 2`: 3 pt dash, 2 pt gap), corners (sharp, round,
  bevelled) and ends (flat, round, square).
- **Corners** rounds a rectangle's corners.
- Wherever a colour is typed, it can be `#RRGGBB`, four CMYK ink percentages such as `0 20 80 10`, or a
  swatch's name.

### Swatches

**Swatches** (bottom left) are named colours for the whole project.

- Select a shape and press **+** to keep its colour as a swatch, then name it.
- Choose **Fill** or **Outline** above the swatches, then click a swatch to apply it to the selection.
- Right-click a swatch to **Rename…**, **Change colour…** or **Delete** it. Changing a swatch's colour
  recolours every card that uses it. Deleting one keeps the look: layers that used it keep its colour.
- Name swatches after your game's choices (Fire, Water…) and cards can take their colour from their own data:
  see [Cards that follow their data](card-data-and-rules.md).

### Align

One selected layer aligns to the card; several align to each other. **Space evenly** spreads three or more
layers across or down.

## Text frames

Draw a text frame with **T**, then fill in the **Text** panel:

- **Words**: what the frame says. Put a field's name in braces to show each card's value, for example
  `{Name}` or `Cost: {Cost}`. To type a real brace, double it: `{{`.
- **Font**, **Style** (weight and italic), **Size**, **Colour** and **Line spacing**.
- Alignment across (left, centre, right, justify) and down (top, middle, bottom of the frame).
- **Shrink to fit, down to**: on cards whose text is too long, Hammock makes the text smaller, but not below
  this size.

Warnings appear in the panel when words don't fit the frame on the card you're previewing, when a field name
is misspelt, or when a brace is left open.

### Fonts

Hammock can use fonts installed on your computer, but for a project that looks the same everywhere, use
**Add font to project…** (the **+** in the Text panel) to copy TrueType or OpenType files into the project's
`fonts/` folder. They're marked "in project" in the font list and kept in snapshots.

If a frame's font is neither installed nor in the project, a stand-in is shown, the font is marked
"(missing)", and PNG export tells you which cards used a stand-in.

Text frames are deliberately plain for now: rich rules text (keywords in bold, symbols such as `{R}`, styles)
is Phase 3.
