# Designing templates

[← Hammock guide](README.md)

The **Design** tab, next to Cards at the top, is where you draw a set's card. It works like an Illustrator
artboard: you draw layers on the card, and every card of the set is drawn from that design with its own data.

![The Design tab](images/design.png)

## Templates

The **Templates** panel (top left) lists the project's templates.

- **+** makes a new template: from a [starting layout](starting-layouts.md), an empty one, or a copy of one you have. A set's first template is used for all its cards.
- **Used for…** chooses which cards of the set use which template, so units, spells and sagas can each have their own.
  Under its name, each template says what it is for. See
  [A template for each kind of card](templates-for-cards.md).
- **Duplicate**, **Rename…** and **Delete…** (under the list, or right-click a template) do what they say. Before
  deleting, Hammock tells you what happens to the cards that use the template.
- **Save layout…** keeps the template as a [starting layout of your own](starting-layouts.md#keeping-your-own), for any project.
- **Sideways** turns the side you see to landscape, or back to upright.
- **The size above the canvas**, such as 63 mm × 88 mm, changes the size of the set's cards, or only of this template's: see [Card sizes](card-sizes.md).
- **Preview with** (above the canvas) picks which card's data the canvas shows while you design. Switch it to
  check a design against short and long names, different types, and so on. It is always the card selected in
  **Cards**: choose a card there (in the grid or the gallery, found with Find cards or not) and Design shows it
  on its own template; choose one here and Cards selects it, and its template opens. The lock beside the list
  [keeps the template](templates-for-cards.md#going-from-a-card-to-its-template) instead. A red ⚠ beside a card's name
  means some of its text doesn't fit.

### Card backs

A template can have a **back**: the other side of its cards, designed on the canvas like the front.

- Under the templates list, the **Back** list chooses it: **No back** (fronts only), **New back** (an empty one
  to design, the size of the front), or the back another template already uses, to share it. One back for the
  whole game is the usual case; each card type can also have its own.
- **Front** and **Back** beside it switch the canvas between the two sides of the selected template. A back is a
  template like any other: layers, fields, rules and symbols all work on it, and **Preview with** shows it with
  the same card. **Rename…** and **Delete…** act on the side that's showing.
- Backs aren't listed among the templates themselves: you reach a back from its front. Deleting a front deletes
  its back too, unless another template shares it.

The canvas shows three edges: the **bleed** (the artboard's outer edge, which is trimmed off), the **trim**
(the card's real edge) and the dashed **safe area** (keep text inside it). Edit → Preferences sets whether
the artboard is drawn as an outline or filled, and in which colour.

Around the card is the **pasteboard**, as in Illustrator. Anything dragged off the card stays there, faded, so you
can still find it, select it and drag it back. Only what lies inside the bleed is exported and printed.

## Moving around

- Scroll to move up and down; Shift+scroll moves sideways.
- Ctrl+scroll (or Alt+scroll) zooms where the pointer is; Ctrl++ and Ctrl+- zoom in steps.
- Hold **Space** and drag, or drag with the middle mouse button, to pan.
- **Ctrl+0**, or the last tool button, fits the card in the window.

### Rulers and guides

Rulers run along the top and left of the canvas, in millimetres from the card's top-left trim corner (the same
place X and Y count from in the Properties panel).

- Drag from the **top ruler** for a guide across the card, or from the **left ruler** for one up and down. While you
  drag, it snaps to the card's edges and centre and to your layers; otherwise it lands on the nearest 0.1 mm.
- Drag a guide to move it; drag it back onto a ruler to remove it. Undo works on guides too.
- Layers you move snap to guides.
- Guides are saved with the template and never print.
- The **View** menu shows or hides the rulers (**Ctrl+R**) and the guides (**Ctrl+;**), and **locks** the guides
  (**Ctrl+Alt+;**) so clicks reach the layers under them. These settings are yours, the same in every project.

## Tools

The tool strip on the left of the canvas, top to bottom:

| Tool | Key | What it does |
|---|---|---|
| Selection | V | Select, move, resize and turn layers |
| Direct selection | A | Move the points, handles and lines of paths and shapes; move a card's art inside its frame |
| Pen | P | Draw paths, and add or remove points |
| Add point | + | Click a line to put a point on it |
| Remove point | − | Click a point to take it out |
| Anchor point | Shift+C | Turn points into corners or curves, and bend lines |
| Scissors | C | Cut a path |
| Symmetry | Shift+M | [Mirror mode](#symmetrical-shapes): draw or edit one side, and the other follows |
| Rectangle | M | Drag to draw a rectangle |
| Ellipse | L | Drag to draw an ellipse |
| Card art frame | F | Drag to draw the box each card's art appears in |
| Text frame | T | Drag to draw a text box |
| Place | Ctrl+Shift+P | Put a picture or SVG drawing on the card ([Pictures and card art](pictures-and-card-art.md)) |

While drawing or resizing, **Shift** keeps squares, circles and proportions, and **Alt** works from the centre.

### Selecting and arranging

- Click a layer to select it; **Shift-click** adds or removes layers; drag on empty canvas to select with a
  box. Ctrl+A selects all.
- Drag the square handles to resize. Just **outside a corner**, the pointer becomes a curved arrow: drag to turn
  the selection (Shift: in 15° steps).
- Arrow keys nudge by 1 pt, Shift+arrow by 10 pt. Esc cancels a drag in progress.
- **Smart snapping**, as in Figma. Moving layers snaps to the card's edges, bleed, safe area and centre lines, to
  guides and to other layers. Between two layers in a row or column, a layer settles where the gaps on both sides are
  equal; after a row of evenly spaced layers, it settles the same gap along. The gaps show in millimetres as you
  drag, along with the distance to the nearest layer on each side.
- Resizing snaps the moving side to the same lines, or the layer to another layer's width or height (both sizes
  show). It doesn't snap while **Shift** keeps proportions, or on a turned layer.
- **Smart selection**, as in Figma. Select layers that are evenly spaced in a row or column and a **handle** appears
  in each gap, with a **dot** on each layer. Drag a handle to change every gap at once, or type the gap in
  **Spacing** in the Properties panel. Drag a layer's dot along the row to move it to another place; the others close
  up and the spacing stays the same.
- **Points line up with points:** a point you place with the pen, or drag with direct selection, lines up level
  with or straight above other points (and guides), with a dotted line showing which, so straight lines come easily.
  Shift's 45° turns this off.
- Bring forward Ctrl+], send backward Ctrl+[, add Shift for all the way to the front or back.
- **Group** Ctrl+G, **Ungroup** Ctrl+Shift+G.
- **Make clipping mask** Ctrl+7: select a shape on top of what it should clip; the top shape becomes the mask.
  **Release clipping mask** Ctrl+Alt+7.
- **Copy** Ctrl+C, **cut** Ctrl+X, **paste** Ctrl+V: layers land in the same place, in this template or
  [another one](templates-for-cards.md#making-the-next-template-from-one-you-have). **Duplicate** Ctrl+D.
- Delete or Backspace removes the selection.

### Reflecting

Three ways, on any layers, in the layer menu under **Reflect** and in Properties:

- **Flip** where it is: **Shift+H** swaps left and right, **Shift+V** swaps top and bottom.
- **Copy to the other side** (**Alt+Shift+H**) puts a reflected copy across the middle of the card, as far from it as the
  original. **Alt+Shift+V** does the same from top to bottom.

Text moves to where its reflection would be and still reads the right way round. Shadows and bevels keep the light coming from the
same side. The copy is a layer of its own: to keep both sides matching while you work, use symmetry.

### Symmetrical shapes

Mirror mode keeps the two sides of a path the same, always. You work on one side, and the other follows as you draw. It stays on until
you turn it off, so you can come back next week and still change both sides at once.

![Dragging a point of a symmetrical crest: the other side follows](images/symmetry.png)

**Drawing one.** Press **Shift+M** (or the butterfly in the tool strip), and a dashed axis appears down the middle of the card.

1. Click on the axis to start. The pen catches it when you're near.
2. Draw one side. The other appears as you go. A click on the far side counts too: it draws on the side you began.
3. Come back to the axis, and the shape closes by itself. Drag as you click there, and it runs smoothly through the middle.

If you start away from the axis, reaching it finishes an open line. If you never touch it, you get two matching shapes, such as a
pair of wings. Shift+M again turns mirror mode off for the next path.

**Changing one.** With direct selection (A), take hold of a point, handle or line on **either** side.

- Points on the axis slide along it, so the shape never comes apart. Their handles catch when they're level, for a smooth
  middle; pull further for a point, as on a heart or a shield.
- A point dragged across the axis stops on it.
- Drag the **diamond** at the end of the axis to make the shape wider or narrower from its middle.
- **−** on a middle point runs the outline straight across. **Delete** opens the shape there.
- **Ctrl+J** takes an open end to the axis, where it meets its other half.

**Making a shape symmetrical.** Select a path, rectangle or ellipse and press **Shift+M**, or use **Symmetry** in Properties:

- **Left–right**, **Top–bottom**, or both. With both, draw one corner of a card frame and get all four.
- A shape across the middle of the card is cut there, and the side that reaches furthest is kept. A shape to one side gets a twin on
  the other. **Middle of shape** makes it symmetrical about itself instead.
- **Axis** is where the axis is on the card. **Middle of card** brings a finished shape to the middle.
- Turn both buttons off and what you see becomes an ordinary path, with all its points.

### Working inside a group: isolation mode

As in Illustrator, **double-click** a group to work inside it. Everything else fades behind a veil, and a bar
across the top of the canvas shows where you are, such as *Unit frame › Border*.

- Clicks, box selection and Ctrl+A pick only what's inside. New shapes, frames and paths you draw go into the
  group, where you draw them, even if the group has been moved or turned.
- Double-click a group inside it to go deeper. Double-click a **shape**, path or picture to work on it alone.
- **Esc** steps out one level. Click a name in the bar to go back to that level, or the template's name (or
  double-click empty canvas) to leave.
- Choosing a layer outside in the **Layers** panel also leaves.
- A text frame isn't isolated: double-clicking one types in it. A text frame inside a group needs two
  double-clicks: the first goes into the group.

### The pen and direct selection

These work as Illustrator's do, on paths, **rectangles and ellipses** alike. Their pointer shows what a click will do:
**\*** starts a new path, **o** closes the one you're drawing, **+** and **−** add or remove a point, **/** carries an open
path on, a small link joins two, and **^** converts a point or bends a line. A point or handle grows when the pointer is on it.

![The pen part way through a path: the thin curve is what the next click will make](images/pen.png)

**Drawing**

- Click to add corner points; press and drag to add a smooth point with handles. The line to the pointer shows the curve
  the next click will make. Click the first point to close the shape. **Enter** or **Esc** finishes an open path, and so does
  **Ctrl-click** away from it.
- **Ctrl+Z** takes back one point at a time, and **Ctrl+Y** puts it back. **Delete** takes back the last point too. Once
  the path is finished, one Ctrl+Z removes all of it.
- Hold **Ctrl** to move a point, a handle or a line you've already drawn, then let go and carry on drawing.
- **Shift** keeps the next point (and a handle you're dragging) on a 45° line: flat, upright or diagonal.
- While dragging out handles, press **Alt** to turn only the handle ahead, for a sharp turn, or hold **Space** to
  move the point you're placing.
- Click the point you just placed again to drop its handle ahead, so the next line starts straight.
- Click an **end of an open path** to carry it on from there. While drawing, click an end of another open path to
  join the two into one.

**Changing a path or shape with the pen**

- On anything selected, click a line to add a point, or a point to remove it. Hold **Shift** to start a new path there instead.
- **Alt-click** a point to make it a sharp corner; **Alt-drag** one to pull out smooth handles. **Alt-drag** a line to
  bend it, or a handle to turn it on its own.
- Hold **Ctrl** to use direct selection for a moment.

**Direct selection** (A)

- Drag points and handles. **Shift-click** to pick several points, or drag a box around them (it reaches into any path or
  shape, selected or not). Dragging one picked point moves them all, and the arrow keys nudge them.
- Click a **line** to pick it. Drag a curve to bend it, and a straight line to move it; **Alt-drag** a straight line to
  bend it.
- **Delete** removes the picked points **and the lines they join**, so the path opens there. Picked lines go on their own. If
  that leaves an open path in two, each piece becomes its own layer. To take out a point and keep the path whole, use **−**.
- Dragging one handle of a smooth point moves its partner too; hold **Alt** to move it on its own.
- While points are picked, **Properties** has a **Points** section: type their **X** and **Y** (with several picked, that lines
  them up), or press **To corner**, **To smooth**, **Remove** (keeps the path whole) or **Cut here**.

![Two points of a path picked, and the Points section in Properties](images/points.png)

**The tools under the pen**

The small arrow under the pen opens the rest of its group; the pen's button then shows the one you used last. They work on
any path or shape, selected or not.

- **Add point** (+) and **Remove point** (−). **Alt** swaps one for the other.
- **Anchor point** (Shift+C): click a point for a corner, drag one for handles, drag a handle to turn it alone, or drag a line to
  bend it.
- **Scissors** (C): click a line or a point to cut there. A closed shape opens; an open path becomes two layers.

**Join** (**Ctrl+J**) closes the selected open path, or joins two selected open paths at their nearest ends.

**Rectangles and ellipses** stay "live", with their size and corners set in Properties, until you change one of their points
or lines. Then the shape becomes a path that looks the same and keeps its colours and data links; one **Ctrl+Z** brings the
live shape back. Moving all of its points together keeps it live. **Convert to Path** in the layer menu changes every
selected rectangle and ellipse at once.

## The panels

### Layers

The **Layers** panel (left, under Templates) lists the template's layers, top layer first.

![The layer menu](images/layer-menu.png)

- On each row: the **eye** shows or hides the layer, and the **lock** stops it being selected on the canvas. A row
  with an eye-and-tick mark shows only on some cards (see [Show only when](card-data-and-rules.md#show-only-when)).
- The **bin** at the foot of the panel (or the Delete key) deletes the selected layers. Undo brings them back.
- **Double-click** a layer's name (or press **F2**) to rename it in place: Enter keeps the new name, Esc puts the
  old one back. Good layer names pay off later: variant rules refer to layers by name.
- **Drag** rows to reorder them. Drop on the top or bottom half of a row to go above or below it, or on the
  middle of a folder or group to go inside it; a line or a box shows where. Layers stay where they are on the
  card.
- **Ctrl+D** duplicates the selected layers: each copy sits just above its original and looks the same on every
  card (it takes the original's colours from fields, Show only when and variant rules).
- **Right-click** for the layer menu: Rename, Cut, Copy, Paste, Duplicate, [Reflect](#reflecting), [Symmetrical](#symmetrical-shapes), Join, Convert to Path, Create Outlines, Delete,
  Show only when…, [Edit look…](looks-and-nodes.md), Put in a new folder, Group, Ungroup, Bring to front, Send to back.

#### Folders

The folder button at the foot of the panel puts the selected layers into a new **folder** (with nothing selected,
it adds an empty one; drag layers into it). The arrow beside a folder opens and closes it.

- **Hiding** a folder hides everything in it; **locking** it locks everything in it. Its layers show faintly in
  the panel while it is hidden.
- Folders only organise the panel: clicking on the card still picks the layer inside, so you can keep a cost badge's
  disc and number together without having to open a group to edit them. (A **group**, Ctrl+G, is picked and moved
  as one, as in Illustrator.)
- **Show only when** on a folder shows or hides all of it on each card.

### Properties

Name, position (X, Y), size (W, H), angle and opacity of the selected layer, in millimetres. You can type
other units, such as `0.25in` or `12pt`, and Hammock converts them.

The small square of nine points beside X, Y, W and H is the **reference point**, as in Illustrator's Transform
panel. Click a point (or use the arrow keys on it): X and Y then give that point of the layer, a corner, the middle
of a side or the centre, and a size or angle you type keeps it still. It starts at the centre, so typing an angle
turns the layer in place.

**Blend** says how the layer mixes with what is beneath it, with the same sixteen modes as Illustrator: Multiply
darkens (shadows, textures over art), Screen lightens (glows, light), Overlay adds contrast, and so on. It works on every
layer, group and folder.

- Over bare paper a layer keeps its own colour, as on an empty artboard. Put a background under it to blend with.
- A group left at Normal and 100 % is only a folder: the layers in it blend with what is under the group. Give the group a mode of
  its own and it blends as one.
- A layer with a look blends look and all.
- Printing with a CMYK profile mixes inks rather than light, so some modes (Difference and Exclusion most) come out
  differently. **View > Proof Colours** shows how they will print.

Pictures and card art frames also have **Scaling**: see
[Pixel art](pictures-and-card-art.md#pixel-art).

#### Number boxes

Every number box in Hammock works the same way:

- **Drag** on the box, up to raise the number and down to lower it. One drag is one Undo step.
- **Click** the box to type a number (the old one is selected, ready to type over).
- While typing, the **Up** and **Down** arrow keys step it.
- Hold **Shift** for steps ten times bigger, or **Alt** for steps ten times finer.

Edit → Preferences → Panels switches dragging to **left and right** if you prefer.

### Fill and outline

- **Fill**: none, a colour, a linear gradient or a radial gradient. Gradients have an angle and colour stops
  you can add and remove; shape them on the card with the Gradient tool (below).
- **Outline**: colour, width, dashes (for example `3 2`: 3 pt dash, 2 pt gap), corners (sharp, round,
  bevelled) and ends (flat, round, square).
- **Corners** rounds a rectangle's corners.
- **Text** can have an outline too: select a text frame and tick **Outline**. It starts white around dark words and black
  around light ones. The line sits **behind** the letters and its whole width shows, so a thick one never eats into
  them. Its colour can come from a card field, like a shape's. Symbols in the text get none.
- For **cut-out art**, use the **Outline** effect in the node panel instead: it follows the see-through edge (see
  [Ready-made effects](looks-and-nodes.md#ready-made-effects)).
- Click any **colour chip** (fill, outline, text colour, a gradient stop) to open the colour picker. You can also
  type a colour in the box beside it: `#RRGGBB`, four CMYK ink percentages such as `0 20 80 10`, or a swatch's
  name.

### The Gradient tool

Press **G** (or pick the gradient button under the pen) and click a shape filled with a gradient. Its gradient shows
on the card, as Illustrator's does:

- **Drag the round start or the square end** to move them. Hold **Shift** for 45° steps. On a radial gradient the
  round handle is the centre and the square sets the size, with its edge shown dashed.
- **Drag a colour square** along the line to move that colour. Drag it well away from the line to take it off (a
  gradient keeps at least two).
- **Drag a diamond** to move the midpoint, where the two colours either side are half and half: towards a colour, and
  the next one takes over sooner.
- **Drag across a shape** to draw its gradient afresh from where you start to where you let go. A shape with a flat
  colour gets a gradient from that colour to black.

Add colours and type exact positions in the Fill panel.

### The colour picker

The colour picker works like Photoshop's and Illustrator's.

![The colour picker](images/colour-picker.png)

- Pick in the big square (saturation across, brightness down) and the hue strip beside it.
- **New** is the colour you're making; click **Current** to go back to the colour you started with.
- Type **H S B**, **R G B**, a **#** hex code or **C M Y K** inks: they all follow each other. Typing inks
  keeps the colour as CMYK, for print.
- Click one of the project's **swatches** to use it (the layer then follows the swatch if it changes), or
  **Add to swatches** to keep the new colour as one.
- For a layer's fill, outline or text colour, the **Colour by field** page takes the colour from each card's
  data instead (see [Colour by field](card-data-and-rules.md#colour-by-field)).
- **OK** applies the colour; **Cancel** leaves everything as it was.

### Swatches

**Swatches** (bottom left) are named colours for the whole project.

- Select a shape and press **+** to keep its colour as a swatch, then name it.
- Choose **Fill** or **Outline** above the swatches, then click a swatch to apply it to the selection.
- Right-click a swatch to **Rename…**, **Change colour…** (in the colour picker) or **Delete** it. Changing a swatch's colour
  recolours every card that uses it. Deleting one keeps the look: layers that used it keep its colour.
- Name swatches after your game's choices (Fire, Water…) and cards can take their colour from their own data:
  see [Cards that follow their data](card-data-and-rules.md).

### Align

One selected layer aligns to the card; several align to each other. **Space evenly** spreads three or more
layers across or down.

## Text frames

Draw a text frame with **T**, then fill in the **Text** panel:

- **Words**: what the frame says. Put a field's name in braces to show each card's value, for example
  `{Name}` or `Cost: {Cost}`. To type a real brace, double it: `{{`. You don't have to type the braces: the
  **field button** at the top of the Text panel puts a field where the cursor is, and dragging a field from the
  **Card data** panel onto the frame offers to show it there (see
  [The Card data panel](card-data-and-rules.md#the-card-data-panel)).
- **Font**, **Style** (weight and italic), **Size**, **Colour** and **Line spacing**.
- Alignment across (left, centre, right, justify) and down (top, middle, bottom of the frame).
- **Shrink to fit, down to**: on cards whose text is too long, Hammock makes all of the frame's text smaller,
  keeping the sizes in proportion, but not below this percentage of them (60% to start with).

Warnings appear in the panel when words don't fit the frame on the card you're previewing, when a field name
is misspelt, or when a brace is left open. On the canvas, a frame whose words don't all fit gets a small red
plus at its bottom-right corner, as in Illustrator.

### Lettering: Create Outlines

For fixed lettering, such as a logo or a title that is the same on every card, select the text frame and choose
**Create Outlines** in the layer menu (**Ctrl+Shift+O**), as in Illustrator. The words become shapes, one per
colour, in a group with the frame's name: they look exactly the same, need no font any more, and their points can
be edited with direct selection. An outline becomes a path of its own beneath them. Make the group a symbol to use it
elsewhere.

A frame can't be outlined when it shows card data (its words change from card to card), when its colour (or
its outline's) comes from card data, when its font is missing (the shapes would be in the wrong font), when some words don't fit the
frame, or when it shows symbols. Hammock says which.

### Typing a card's words on the card

With the selection tool, **double-click** a text frame on the canvas to change the words of the card you're
previewing (the one chosen in **Preview with**). A box opens just under the frame and shows the words as your
card data holds them, with the stars of **bold** and *italic* and the braces of `{Symbols}`. The card redraws as
you type, so you see at once whether the words fit.

![Typing the rules text on the card](images/edit-on-card.png)

- **Enter** starts a new paragraph in a multi-line field, and **Shift+Enter** a new line inside the paragraph. In a
  one-line field, such as a name, Enter finishes.
- **Ctrl+Enter**, or clicking anywhere else, finishes. The change is one step for **Undo**.
- **Esc** cancels and leaves the card as it was.
- When a frame shows several fields, the box opens on the field of the line you double-clicked. The list at
  its top switches to another one.
- Only text fields are typed on the card. A frame showing only numbers, choices or the template's own words
  says so; change those in the card grid or the card panel.

You can also do this from the Cards tab: see
[Showing a card large](set-gallery-and-export.md#showing-a-card-large-and-editing-its-words).

### Several fields in one frame: paragraphs

A rules box often holds a keyword line, the effect and some flavour text, each in its own look. One text frame can
hold them all as **paragraphs**, stacked down the frame:

- The list at the top of the Text panel shows the frame's paragraphs. Choose one to change its words and look;
  **+** adds a paragraph after it in the same look, **−** removes it, and the arrows move it up or down.
- **Space before** and **Space after** set the gap between paragraphs. Where both meet, the larger one is used.
- **Space between** sets the gap between the paragraphs of one field's value: each line typed in a cell is a
  paragraph of its own (see [Paragraphs and bullets in your card data](#paragraphs-and-bullets-in-your-card-data)).
  Space before and after go around the value as a whole.
- **Bullet** is the mark shown before a bulleted line, and **Indent** how far in that line's words start, the
  bullet hanging in the space. Leave the indent empty (**Auto**) to start the words just past the bullet.
- **Line above** draws a thin rule between this paragraph and the one before, with its own **Thickness**,
  **Inset** (how far in from each side) and **Line colour**.
- On a card where all of a paragraph's fields are empty, the paragraph disappears, with its space and its line:
  the paragraphs below move up. A paragraph with no fields always shows.
- Alignment down the frame and shrinking are for the whole frame: all its paragraphs move and shrink together.
- **Rules text** styles the glossary's keywords in this paragraph, adds their reminder text, and applies your text
  rules (see [Keywords and reminder text](#keywords-and-reminder-text) and
  [Text rules](#text-rules-styling-by-pattern)). Tick it for the paragraphs that hold a card's rules.

### Paragraph styles

A **paragraph style** is a named look that paragraphs in any of the project's templates can share, as swatches do
for colours. Change the style once and every paragraph in it changes, on every template.

- To make one, style a paragraph the way you like, then press **+** beside **Para style** and name it. That
  paragraph now uses it.
- To use one, choose it in the **Para style** list. The paragraph takes its look.
- While a paragraph uses a style, the font, size, colour, spacing and line controls change **the style**, and so
  every paragraph in it; the panel reminds you. To change just this paragraph, choose **None** first: it keeps its
  look and is on its own from then on.
- The pencil renames the style; the bin deletes it. Paragraphs that used a deleted style keep their look.

When several text frames are selected, the panel changes all their paragraphs at once, and those paragraphs stop
using their styles.

### Fonts

Hammock can use fonts installed on your computer, but for a project that looks the same everywhere, use
**Add font to project…** (the **+** in the Text panel) to copy TrueType or OpenType files into the project's
`fonts/` folder. They're marked "in project" in the font list and kept in snapshots.

If a frame's font is neither installed nor in the project, a stand-in is shown, the font is marked
"(missing)", and PNG export tells you which cards used a stand-in.

### Bold and italic words in your card data

A card's text can style its own words with **Markdown**, the same stars and underscores used in chat apps,
GitHub and many note apps. Type them in the grid, the card's details or your spreadsheet:

| You type | The card shows |
|---|---|
| `**+5 ATK**` | **+5 ATK** (bold) |
| `*Flying*` or `_Flying_` | *Flying* (italic) |
| `***Legendary***` | ***Legendary*** (bold italic) |
| `~~3~~ 2` | ~~3~~ 2 (struck through) |
| `\*` | a plain star: the backslash stops it styling |
| `` `**` `` | `**` as typed: words between backticks are never styled |

Good to know:

- Hammock follows Markdown's own rules exactly, so a lone star (`2 * 3`) or underscores inside a word
  (`snake_case`) stay as typed.
- Bold words in a bold frame are set in the family's black face when it has one; italic words in an italic frame
  stand upright, as typesetters do.
- Lines starting with `1.`, `+`, `*`, `#` or `>` are card text, not lists or headings: they show as typed. A line
  starting `- ` is a bullet: see below.
- Only text fields are read this way. The frame's own words in the Text panel, and numbers, choices and yes/no
  values, always show exactly as typed.

### Paragraphs and bullets in your card data

Each line of a card's text is a **paragraph**, as a return makes one in InDesign. So a card with three abilities,
one per line, can have them spaced apart: set **Space between** in the Text panel (or in its paragraph style).

- To break a line **inside** a paragraph, without starting a new one, press **Shift+Enter** in Hammock's text
  boxes. In your spreadsheet, end the line with a backslash `\`, as Markdown writes it: that's what Shift+Enter
  types.
- A line that starts with a dash and a space, `- Draw a card`, is a **bullet**: the frame's bullet mark hangs
  before it and its wrapped lines start in under the words, not under the bullet. To start a line with a plain dash,
  type `\-`.
- A blank line between two lines is an empty paragraph, as two returns are.

| You type | The card shows |
|---|---|
| `Choose one:` ⏎ `- Draw a card` ⏎ `- Gain 2 gold` | "Choose one:", then two bullets |
| `Flying` ⏎ `When this enters play, draw a card.` | two paragraphs, **Space between** apart |
| `Fast\` ⏎ `and quiet` | one paragraph on two lines |

Projects made before 0.10 look the same until you set a space between, except lines that start with `- `, which now
show as bullets.

### Symbols: small pictures in the text

Card text can show small graphics among its words: a cost coin, an attack icon, a "tap" arrow. Each is a
**symbol** in the project's library, with a name. Write the name in braces in your card data, `{ATK}`, and the card
shows the symbol there, sized with the text and moving with it as lines wrap and frames shrink.

The **Symbols** panel in the Design view (on the right, under Text) keeps the library:

- **+** adds symbols from picture files (PNG, JPEG, TIFF and the like, copied into the project's `assets/` folder)
  or SVG files (turned into shapes, as placing one does). Each is named after its file.
- The second button makes a symbol of the **selected shapes**, as they look on the card. They stay in the template.
  Text frames and art frames can't become symbols.
- The panel shows the symbols as a grid of pictures, with what to type for each, like `{ATK}`, under it. Choose one
  to set how it sits in the text:
  - **Sits**: **On the baseline**, standing on the line like a letter, or **Centred on the letters**, its middle at
    the middle of the lowercase letters, where icons among words usually look right.
  - **Size**: its height as a percentage of the text size. 100% is as tall as the type is big.
  - **Take the text's colour**: the symbol is drawn in the colour of the words around it, keeping only its shape.
    Handy for one-colour icons in text of different colours.
- Right-click a symbol to rename or delete it.
- **Double-click a drawn symbol** (one made from shapes or an SVG) to edit it, as Illustrator's symbol editing: it
  opens alone on its own artboard, in isolation mode, with every drawing tool, and every card that shows it updates
  as you work. The bar across the top says **Symbol:** and its name; press **Esc**, double-click an empty spot, or
  click the template's name on that bar to go back. A symbol looks the same on every card, so while it is open the
  text and art frame tools, Card data, Variant rules and Preview with are put away, and any swatch you use becomes a
  plain colour in it.
- **Double-click a picture symbol** (one from a PNG or similar) to **replace** it from a file: it can't be drawn on.
  Its name, how it sits, its size and its colour setting stay; its proportions become the new picture's.

Good to know:

- Capitals don't matter: `{atk}` shows the symbol called ATK.
- A name in braces that no symbol has is **shown as typed, in orange**, on screen and in exported cards, so a typo is
  easy to spot. (If a keyword has that name, it shows as the keyword instead: see
  [Keywords and reminder text](#keywords-and-reminder-text).) The Text panel says so, and PNG export lists the cards that have one. Add the symbol, or fix the
  spelling.
- To type a real brace in card data, put a backslash before it: `\{`.
- In a frame's own words in the Text panel, braces name a field first. If no field has the name but a symbol does,
  the frame shows the symbol: `Pay {Mana}:` works there too.
- Renaming or deleting a symbol doesn't change your card data: text with the old name shows in orange until a
  symbol has that name again.
- Symbols belong to the project and are kept in snapshots with it.

### Keywords and reminder text

A card game names its rules with **keywords**, like Flying or First strike, and often explains one in brackets after
it: "Flying (It can't be blocked except by units with Reach.)". Hammock's keyword glossary does both by itself, on
every card, so your card data just says "Flying".

The **Keywords** panel in the Design view (on the right, under Symbols) keeps the glossary:

![The Keywords panel](images/keywords-panel.png)

- **+** adds a keyword. It starts out bold, with no reminder yet.
- **Found in your cards** lists words your cards already use as keywords: ones explained in brackets, chosen in a list
  field such as Keywords, set in bold, on a line of their own, or written with a capital mid-sentence. **+** adds one,
  with the explanation in brackets as its reminder; **Add all** adds the lot; **✕** stops suggesting it. Point at a word
  to see why it is there. Nothing changes on your cards until you add one.
- Choose a keyword in the list to set:
  - **Also written**: other ways your cards write it, separated by commas, such as `flies, flew`. Capitals never
    matter.
  - **Look**, **Font** and **Colour**: how the keyword differs from the text around it. "As the paragraph", "The
    paragraph's font" and an empty colour keep the paragraph's own. Type a hex colour or a swatch's name.
  - **Reminder**: what the keyword means, **without brackets**. Hammock adds the brackets. Stars and `{Symbols}` work
    in it as in card data.
  - **Show it**: **Never**, **After first use** (only the first time the keyword appears on a card) or **After every
    use**.
- **Reminder text, for every keyword**: the look and colour of all reminders. Italic to start with.
- **Reminder text on this template**: untick it for a template whose players know the game. Its keywords are still
  styled, without reminders.
- Right-click a keyword to rename or delete it.

Keywords are only looked for where you ask. In the **Text** panel, tick **Rules text** for the paragraphs that hold
rules text. Leave it off for names and titles, so a card called "Flying Fox" keeps a plain title. If the paragraph
uses a paragraph style, ticking it there changes the style, and so every paragraph in it.

Good to know:

- Keywords are found as whole words: "Flying" isn't found inside "Overflying".
- Where two keywords could match, the longer one wins: "First strike" before "First".
- "After first use" counts once per card, reading the card's text frames from top to bottom.
- Where a card already explains the keyword in brackets itself, Hammock doesn't add its reminder a second time.
- A keyword in braces, `{Flying}`, shows as the keyword when no symbol has that name, even in a paragraph that doesn't
  look for keywords. A symbol of the same name wins.
- Words between backticks, and the words of a symbol, are never styled as keywords.
- Keywords and the reminder look belong to the project and are kept in snapshots with it.

### Text rules: styling by pattern

**Text rules** style every piece of text that matches a pattern, like InDesign's GREP styles: text in brackets in
italic, `+2` and `−1` in bold red, words in capitals in another font. They work in the same paragraphs as keywords:
the ones with **Rules text** ticked in the Text panel.

The **Text rules** panel in the Design view sits under Keywords:

![The Text rules panel](images/text-rules-panel.png)

- **+** opens a menu of ready-made rules: **Text in brackets in italic**, **+N and −N in bold**, **Numbers in bold**
  and **Words in capitals in bold**, or **Your own pattern** to type one.
- Each row has a box to switch the rule on or off, its name, and how many cards it styles something on. A warning
  mark means its pattern can't be used, so it styles nothing for now.
- Choose a rule in the list to set:
  - **Pattern**: what to find, as a *regular expression* (the same idea as GREP). `\d+` finds numbers, `\([^)]*\)`
    text in brackets, `\b(Tap|Untap)\b` either word. Press Enter or click away to apply it. If Hammock can't read
    it, it says so under the box.
  - **Ignore capitals**: tick it so `tap` finds "Tap" and "TAP" too.
  - **Look**, **Font** and **Colour**: as for keywords. What you leave as the paragraph's stays the paragraph's.
  - **On every template**: untick it to keep the rule to some templates, then tick the ones it's for.
- Right-click a rule to rename it, move it up or down, or delete it.

Good to know:

- Rules apply in the list's order. Where two find the same words, the lower one's look goes on top of the higher
  one's: with brackets in italic above numbers in bold, the 2 in "(+2 strength)" is bold italic.
- Rules also style keywords and reminder text, on top of their own look.
- Words between backticks are never styled. A pattern for words or numbers stops at a symbol; one that takes in a
  tinted symbol gives it its colour.
- Text rules belong to the project and are kept in snapshots with it.
