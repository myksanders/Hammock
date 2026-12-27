# Looks and the node panel

[← Hammock guide](README.md)

> **In a hurry?** [Adding a drop shadow](#adding-a-drop-shadow) takes four steps, and every other
> [ready-made effect](#ready-made-effects) is added the same way.

A layer's **look** is how its picture is changed before it lands on the card: a shadow behind it, a glow, a bevel,
its colours adjusted. Hammock builds a look from small steps called **nodes**, wired together in the **node panel**
under the canvas, as in Blender or Houdini.

![The node panel under the canvas, showing a bevel that follows the shared light](images/node-panel.png)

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
| Cyan | A shape (an outline that stays sharp in print) |
| Grey | A number |
| Blue | A length (mm, pt or in) |
| Pink | A colour |
| Orange | Yes or no |
| Purple | Text |
| Green, a diamond | [Points](#points-and-copies): places to put something |
| Pale pink, a square | A [row of colours](#rows-of-colours) |

- **Drag from a port** to another to wire them. Only ports that fit join; the wire snaps to them.
- **Drag from an input that has a wire** to pick the wire up: drop it on another input, or let go in empty space to
  remove it. An input can have one wire; wiring it again replaces the old one.
- A wire carrying a value shows it at its middle, worked out for the card chosen in **Preview with**. A picture wire
  shows a small picture of the layer as it is at that point, on a checkerboard where it is see-through; a shape wire
  shows the shape, and a points wire its points over the faint layer. Spread the nodes apart if a wire is too short for its picture.
- To quieten a busy graph, turn the wire pictures off with the picture button in the panel's bar. Hammock remembers it,
  and doesn't draw them at all while they are off.
- **Let a new wire go over empty space** to be offered only the nodes that fit it, the likeliest first. The one you pick
  is added there, already wired. It works backwards too: pull a wire out of an input to see what could feed it.
- An input with no wire uses the node's own value, shown on the node. Change it in the side panel.

## Adding, choosing and changing nodes

- **Shift+A**, a right-click in the panel, or the **+** button opens **Add node** at the pointer. With one node
  selected, what usually comes after it is listed first with a sparkle; add one and it goes straight into the wire after
  that node, moving the rest over. Type to search,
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

### Copying nodes and looks

**Ctrl+C** copies the chosen nodes, **Ctrl+X** cuts them, and **Ctrl+V** pastes them at the pointer, with the wires among them. Paste into
another layer's look, a group, or another template of the project. To give a layer a whole look, press Ctrl+A and Ctrl+C in the
look you have, choose a layer without one, and press Ctrl+V in the panel.

### Rows of colours

**Gradient** and **Gradient map** take more colours between their ends. The bar in the side panel shows the run:

- **Click** the bar to add a colour there, and **drag** a colour along it to move it.
- **Drag it off** the bar, or press Delete, to remove it.
- The boxes under the bar set the chosen colour and its place exactly.

A row can also stand by itself, such as the **Colours** of [Scatter](#making-many): there every colour is used as it is, and the bar shows them side by
side. The **Colours** node holds a row for several nodes to share.

### Settings that choose

Some settings are words, such as a faux foil's **Colours**: *gold*, *silver* or *rainbow*. The small arrow beside the box lists them. As they are
words, a card field can choose too: wire **Card field** into Colours, and a card whose Rarity says *gold* gets gold.

### Reading a node

- The **colour of a title** says what the node is for: pictures, colours, shapes, values, logic, card data, effects.
  Add node uses the same colours.
- The **light** at the top right says how long the node took to draw at this zoom: green is quick, amber is noticeable, red
  takes a whole screen frame (a 60th of a second) or more. Point at it for the time and the node's share of the look. The
  whole look's time is in the panel's bar. A node without a light draws nothing of its own.
- The **?** beside it explains the node, and lists what it takes and gives.
- The **Layer** node lists the layer's own properties as they are on the preview card: a text's font, style, size and
  colour; a shape's fill, outline and corners; every layer's width and height. Wire them on, and the look follows the
  layer. They are changed in the layer's own panels, not here, so there is only ever one fill.

### While you work

Hammock shows a slow look at once in a rougher version while you drag, zoom or turn the light, and swaps in the sharp one
a moment after you stop. Export and print always wait for the sharp one.

## Groups

A **group** packs several nodes into one, with a ▸ after its name. Hammock's ready-made effects, such as
**Drop shadow**, are groups you can open and change. A group's own inputs can hold values, shown on the group and in
the side panel, so a whole effect is set from one place.

- **Ctrl+G** groups the chosen nodes; **Ctrl+Shift+G** ungroups.
- **Tab** or a double-click opens a group to work inside it; **Tab** again steps back out. The bar at the top of
  the panel shows where you are (the layer, then each group); click a name to go back to it.

## The nodes

**Add node** lists every node under its family. Most have settings you can also wire, so a card field can drive
them (a bigger glow for a higher cost, say).

**Picture** nodes work on the layer's picture:

| Node | Does |
|---|---|
| Blur | Softens the picture. |
| Offset | Moves it. |
| Alpha | Keeps only how much it covers each point, in black. |
| Fill | Paints it all one colour, keeping its shape and softness. |
| Opacity | Makes it more see-through. |
| Blend | Puts one picture on another, in any of the blend modes that layers have. |
| Grow / Shrink | Spreads the edge out (or pulls it in) evenly; growing rounds the corners. |
| Distance from edge | Grey that goes from black at the edge to white further in (or fades out from the edge, *outside*). |
| Mask | Keeps a picture only where another covers it (or is bright, or *doesn't* cover it, with **Invert**). |
| Composite | Puts two pictures together: in front, behind, only inside the other, or only outside it. |
| Height to normal | Reads brightness as height (white high, **Depth** above black): the first half of a bevel. |
| Light | Lights a height-to-normal picture from a direction, in a colour; or, with **Part**, only its highlights or only its shadows. |
| Noise | Grey texture: soft clouds, cells, paper *fibres* or *scratches*, laid out differently on each card. **Stretch** draws it out along an angle, as brushing does. |
| Solid colour | One colour over the whole area. |
| Gradient | From one colour to another, with [more between](#rows-of-colours): in a line, in circles, *around* the middle or in a *diamond*. **Repeat** runs it several times; **Shift** moves its start. |
| Picture file | One of the project's pictures, such as a paper or a cloth: over the layer (*cover*, *stretch*) or as a *tile* of a size you set. |
| Card art | The card's own art, laid over the layer. |
| Warp | Pushes a picture about by how light another one is. Noise in **By** makes torn and wobbly edges; *by its slope* bends the picture as uneven glass does. |
| Transform | Scales, turns or mirrors, about the layer's middle or a corner. |
| Pattern | Lines, dots, checks, hexagons, rays or a weave. A picture in **Tone** sets how thick each mark is, which makes a halftone. |
| Streak blur | Smears one way: *along* an angle, *around* the middle or *out* from it. |

**Colour** nodes change a picture's colours: **Invert**, **Threshold** (black or white), **Levels** (black point,
white point, gamma), **Curves** (lift or lower shadows, midtones, highlights), **Hue / saturation** and **Gradient
map** (darks, middles and lights onto three colours, or onto [as many as you like](#rows-of-colours)).

**Shape** nodes work on outlines. **Layer** gives the layer's outline on its cyan **Shape** output: a shape's own
path, a text's letters, a picture's frame. **Offset outline** moves it out (or in), **Round corners** rounds it,
**Combine shapes** joins two (union, subtract, intersect), and **Outline to shape** makes the band along an edge a
shape of its own. **Transform shape** scales, turns, mirrors or moves it, **Roughen** tears or cuts its edge unevenly, and **Dashes** makes its outline a
row of dashes. **Make shape** makes one from nothing: a circle, rectangle, polygon, star, drop, leaf or ray. **Fill shape** turns a shape into a picture in a colour: a mat behind a panel, a ring, an outer
stroke. Filled shapes stay sharp vectors in print.

**Value** nodes give numbers, lengths, colours, text and yes/no: constants, **Maths**, **Map range** (a cost of 1 to 10 into 0 to 100, say), **Number to length**, **Scale
length** (a percentage of a length), **Direction** (an angle and a distance as a move away from the light), **Mix
colours** (two RGB or two CMYK colours; RGB with CMYK can't be mixed without the print profile, and the node says
so), and **Random**, a number between two others that differs from card to card but is the same every time a card
is drawn. **Card field** reads a field of the card.

**Logic** nodes decide card by card:

- **Compare** and **Compare text** answer yes or no (equal, less than, contains…; text ignores capitals).
- **Switch** gives one of two values (pictures, shapes, points, numbers, lengths, colours or text) by a yes or no.
- **Choose** gives the value whose **When** text matches a **Key**, such as a card's faction, or **Otherwise**:
  wire the Faction field into Key, type *Fire* and *Water* into When 1 and When 2, and set their colours. For more
  than four cases, wire another Choose into Otherwise.

### Points and copies

To make many from one, Hammock splits the job in two: one node says **where**, giving points, and another puts something **there**. Any where goes with any
what, so studs on a frame, rays round a sun and leaves on a tree are all the same few nodes.

![The front and the back of the Studs card: points along the shield's rim, a disc at each, and the finished studs](images/recipe-card-studs.png)

| Where | Gives points |
|---|---|
| Along an edge | Along a shape's outline, by **Count** or by **Spacing** (evened out, so there is never a short gap at the end). **Inset** moves them in, **Shift** moves them on by part of a gap, **On corners** puts one on every corner, and they can face *outwards* or stay *upright*. |
| Around a circle | Round the layer's middle, or part of the way with **Sweep**. |
| Grid | In rows, over the whole layer or a set distance apart. **Shift rows** moves every other row by half, as bricks are laid. |
| Scatter | By chance inside a shape, at least **Apart** from each other if you like. |
| Vary points | Makes points differ in size, turn and place: *by chance*, *in order* from the first to the last, or *by brightness* of a picture wired into **By**. |

| What | Puts there |
|---|---|
| Copy shape | A shape at every point, all as one shape: fill it, or cut something with it. |
| Fill copies | A shape at every point, each in a colour from a row: *in turn*, *by chance*, or *blended* from the first to the last. |
| Copy picture | A picture at every point, such as the layer itself. |

- **A card can set the count.** Every Count can be wired, so a **Card field** makes as many as the card says ([below](#as-many-as-the-card-says)). It is
  rounded to a whole number, and zero gives none.
- When a count goes up, the points that were there stay where they are.
- Copies of shapes stay sharp in print, each in its own ink. Copies of pictures are printed as pictures.
- A node gives **2,000 points** at most, and says so when you ask for more.

## Ready-made effects

Under **Effects** in Add node (Shift+A) are the classic effects, each a group with its settings on the group, as a
picture editor's layer style panel has them:

| Effect | Settings |
|---|---|
| Drop shadow | Colour, Opacity, Angle, Shared light, Distance, Spread, Size |
| Inner shadow | Colour, Opacity, Angle, Shared light, Distance, Choke, Size |
| Outer glow | Colour, Opacity, Spread, Size |
| Inner glow | Colour, Opacity, Choke, Size |
| Bevel | Depth, Size, Soften, Angle, Altitude, Shared light, Highlight colour and opacity, Shadow colour and opacity |
| Emboss | The same as Bevel; the edge rises across the outline, so it shows outside the layer too |
| Colour adjust | Hue, Saturation, Brightness |
| Colour overlay | Colour, Opacity |
| Gradient overlay | Start, End, Angle, Opacity |
| Outline | Colour, Opacity, Size: a solid line around the layer, behind it, following the see-through edge of cut-out art |
| Inner outline | Colour, Opacity, Size: a solid line just inside the edge, so the layer gets no bigger |

To use one, wire **Layer → Picture** into its **Picture**, and its **Picture** into **Look** (or into the next
effect, to stack them). Choose the group to change its settings in the side panel. Quicker: choose the **Layer** node first, press Shift+A, and the
effect goes straight into the wire.

- **Spread** (or **Choke**) is the share of the **Size** that grows the edge before the rest softens it: 0 % is all
  soft, 100 % a hard edge.
- **Depth** is how steep a bevel is, in percent of its size.
- Anything that isn't on the group is a node inside it: open the group (double-click or Tab) to change a blend
  mode, a gradient's style, or to take it apart and build your own.
- Shadows and glows are blended normally, not multiplied or screened as a picture editor does by default, so they
  print in their colour's own inks (see *How looks print*). Open the group to change that if you prefer.

### Materials

Six more effects make the layer look like something real. No photographs are used, so they fit every size, print at the print setup's
resolution, and differ from card to card where they should.

| Effect | Makes | Settings |
|---|---|---|
| Faux foil | Metal foil that catches the light | Colours (*gold*, *silver*, *rainbow*), Shift, Relief, Soften, Shine, and the light |
| Halftone | A comic's dots, larger where the layer is darker | Ink, Size, Angle, Strength |
| Worn ink | An old stamp: rough edges and missing specks | Wear, Roughness, Grain, Seed, Per card |
| Letterpress | Print pressed into thick paper; on a layer larger than the card, the paper itself | Depth, Paper grain, and the light |
| Brushed metal | Steel, brass, or any colour | Colour, Grain, Brushing (*straight*, *round*), Edge, and the light |
| Cloth | Weave with soft folds; the layer keeps its own colours | Colour (a tint), Weave size, Folds, and the light |

![The Faux foil card in Hammock: a beetle in rainbow, with its nodes below](images/faux-foil-nodes.png)

- **Faux foil is printed colour that looks like foil.** It doesn't shine when you tilt the card. For metal that does, see [Real foil and height](#real-foil-and-height).
- **Relief** (Faux foil), **Depth** (Letterpress) and **Edge** (Brushed metal) are lengths: try about a tenth of the layer's size for faux foil.
- Text under a material is printed as a picture, not as sharp letters, so keep small rules text plain. Worn ink stays readable from about 7 pt.

### Making many

Six effects put many of something on a layer, or follow its outline. They are shapes, not pictures, so they print sharp at any size.

| Effect | Makes | Settings |
|---|---|---|
| Studs | Round studs along the edge, lit from the side | Size, Spacing, Inset, On corners, Colour, and the light |
| Sunburst | Rays from the middle to the edge | Rays, Colour, Opacity, Spread (how much of the circle they take up), Turn |
| Scatter | Leaves, dots, stars or confetti strewn over the layer | Mark, Count, Size, Smallest (the smallest, in percent), Colours, Seed, Per card, Show layer |
| Count | As many marks as a number says, in a ring or a row | Number, Mark (*star*, *dot*, *diamond*, *drop*), Layout (*ring*, *row*), Size, Radius, Colour |
| Rough edge | The layer torn along its edge, with a paler rim of paper | Amount, Size (of the bumps), Rim, Rim colour, Seed, Per card |
| Dashes | The outline in dashes: stitches in a frame, or a route on a map | Dash, Gap, Width, Inset, Colour, Show layer |

- Some follow the layer's outline, so they also take its **Shape**. Hammock wires it for you when you add one after a node. Studs added after a Rough edge
  follow the torn edge.
- **Show layer** off leaves only what the effect makes: a tree's crown that is nothing but leaves, or dashes in place of a plain line.
- An effect after Rough edge sees the torn layer, so a drop shadow is torn too.

### Real foil and height

Three effects make a [finish](finishes.md) as well as a picture, or instead of one. Hammock wires their **Foil** or **Height** to the Look node when you add one after a
node. Two of them after each other add up.

| Effect | Makes | Settings |
|---|---|---|
| Foil edge | A rim of foil just inside the edge | Width, Colour |
| Foil sparkle | Stars and fine dust of foil, cut off at the layer's edge | Count, Size, Smallest (the smallest, in percent), Colour, Seed, Per card |
| Raised | The layer standing up from the card, with its colours as they are | Width (how far in from the edge it comes up), Amount (how high, in percent), Soften |

- **Colour** is the ink on the foil. White leaves the metal bare, and gold on silver foil makes gold. Printed without foil, you get that colour.
- **Raised** does more than the button in the Finish panel: a wide, soft edge makes a dome, a narrow one a crisp step. Raise a frame, then the gems on it, and the gems stand
  higher.
- To raise only a foil edge, wire Foil edge's **Foil** into Raised's **Picture** as well, and Raised's **Height** into **Look**.

### As many as the card says

![The Count card in Hammock: the Stars field wired into Number, and seven stars on the card](images/count-nodes.png)

1. Choose the layer the marks go on, such as a round badge, and open its look (Ctrl+Alt+N).
2. Choose the **Layer** node, press Shift+A and add **Count**.
3. Drag from Count's **Number** into empty space, and choose **Card field**. Pick your number field, such as Cost.
4. Go through your cards with **Preview with**, and watch the stars change.

A single mark sits in the middle of the ring, and zero shows none.

### The recipe cards

**Help > Recipe Cards** opens a deck with a card for every ready-made effect. The front shows what the effect is good at. The back shows
how it's made, node by node, from the plain layer to the finished one.

![The recipe cards](images/recipe-cards.png)

The three about foil and height shine on screen. On paper they show their ink: white where the foil would be bare.

![The front and the back of the Faux foil card](images/recipe-card-faux-foil.png)

- It's **your own copy**, made in your Hammock folder each time you choose it, so nothing you do to it can go wrong.
- Every look is **live**. Pick the layer on a card, open the node panel, double-click the effect, and there are its nodes. Copy them to a card of
  your own with Ctrl+C, in the same project, or [save them as a recipe](#recipes-keeping-and-sharing-looks) for another.
- **Count** is on three cards with one template. Go through them with **Preview with**: the front card's stars follow the card's own **Stars** field.
- **Print it** as it is: the deck has print setups for Letter and A4, fronts and backs ([Printing](printing.md)).

## Light, bevels and the shared light

The **Bevel** and **Emboss** effects are a few nodes you can also wire yourself: **Distance from edge** (how wide)
→ **Blur** (to soften it) → **Height to normal** (how deep) → **Light**, with its highlights screened over the layer
and its shadows multiplied.

The project has **one light**, as Photoshop's global light: at first 120° (up and to the left) and 30° above the card.
A Light or Direction node uses it while **Shared light** is ticked, and so do the ready-made effects. Their **Angle**
(and **Altitude**) then have a small sun beside them, on the node and in the side panel, and changing one moves the
light for every shadow and bevel that shares it, on every card, as one step you can undo. Under **Shared light** the
panel says how many other layers that is. Untick it to give an effect a light of its own: it starts from where the
shared light is, so nothing moves until you change it.

## Noise and random, card by card

Noise and Random are laid out from the card's own identity, so each card differs, and the same card always looks the
same, on screen and in print. Change **Seed** for another layout. Untick **Per card** to make every card the same.

## Adding a drop shadow

1. Select the layer, and choose **Edit look…** in its layer menu (or press Ctrl+Alt+N).
2. If it has no look yet, choose **Add look**: you get a **Layer** node wired straight to **Look**.
3. Press Shift+A, type *shadow*, and choose **Drop shadow** (under *Effects*).
4. Wire **Layer → Picture** into the Drop shadow's **Picture**, and its **Picture** out into **Look**.

The shadow shows on the card at once. Choose the Drop shadow to set its colour, opacity, distance, spread and size
in the side panel; the colour can be one of your swatches. Its angle is the shared light's unless you untick
**Shared light**.

## How looks print

On screen and in PNG exports a look is drawn in pixels, like everything else. In the print PDF Hammock keeps as much
as it can sharp:

- The layer itself stays as it was (sharp text and shapes) and the shadow is printed under it as a soft picture, made
  at the print setup's **picture resolution**.
- A shadow or glow in one colour prints in exactly that colour's inks: a shadow in 0 0 0 100 is black ink only, a
  swatch in CMYK keeps its numbers. Other soft parts go through the print profile like photos.
- A look that changes the layer itself (blurring it, say) prints the whole layer as a picture.
- A **filled shape** under or over the layer (a mat, a ring, an outer stroke, studs, scattered leaves) prints as a sharp vector in its own
  inks, not as a picture. A layer cut to a shape, as Rough edge does, stays sharp as well.
- A look that's the same on several cards (a frame's bevel, say) is drawn and stored in the PDF once, however many
  cards and copies show it, so the file stays small and exports quickly.

Proofing (View > Proof Colours) shows a look's colours as the print profile will print them.

## Recipes: keeping and sharing looks

A **recipe** is a set of nodes you keep, to use again in any project or to give to someone else. The **Recipes**
menu at the top of the node panel has three commands:

- **Save Selection as Recipe…** keeps the chosen nodes (or the chosen group) in **your recipes**, under a name you
  give. Your recipes appear in **Add node** (Shift+A) under **My recipes**, in every project. A recipe is added as a
  group, so you can open it and change it; changing it never changes the saved recipe. A group keeps the values set
  on it: save a Drop shadow you've set to your liking, and it comes back the same. (A recipe that holds such values
  needs Hammock 0.15 or later to open.)
- **Share Selection as File…** writes the chosen nodes to a `.hammock-recipe` file you can send to anyone.
- **Bring In Recipe File…** opens a recipe someone sent you. Hammock keeps it with your recipes and adds it to the
  look you're working on.

A recipe's colours and card fields find their way in a new project **by name**: a recipe that used your swatch
**Ink** uses the other project's swatch called Ink, or, if there is none, the same colour as a plain colour. A node
that read a card field called **Power** reads the field called Power, or, if there is none, asks you to choose one. A picture
isn't sent along: a **Picture file** node takes the project's picture of the same name, or says which one is missing.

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
| Ctrl+C / Ctrl+X / Ctrl+V | Copy, cut and paste nodes, also to other layers and templates |
| Ctrl+G / Ctrl+Shift+G | Group / ungroup |
| Tab | Open the chosen group, or step back out |
| M | Mute or unmute the chosen nodes |
| Ctrl+A | Choose every node |
| Home | Show every node |
| Esc | Choose nothing |
| Scroll | Zoom at the pointer |
| Middle-drag, Space+drag or Alt+drag | Pan |

Every change in the node panel can be undone with Ctrl+Z, like any other.
