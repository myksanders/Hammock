# Nodes 2 of 2: geometry

> Status: **built**, 2026-12-27, in the same pull request as [materials and the recipe cards](nodes-materials.md), which
> came first. This is the vision's §5.4, "geometry nodes".

![Studs along an edge, a compass rose, scattered leaves, stars counted by a card, a steered grid, a rough edge with dashes](nodes-geometry.png)

*Sketches of the aim, drawn outside Hammock.*

## Goal
Make many from one: studs along a frame, rays round a sun, leaves scattered, **as many stars as the card says**. It all stays
sharp in print, and the design is worked out for each card. No layer-style panel does this.

**Exit:** the six effects below are ready-made, print as vectors in their own inks, and have their recipe cards; and a card
field sets a count.

## Decisions
- **A. Points are a new kind of wire.** Geometry works in two halves: nodes that say **where** (points) and nodes that put
  something **there** (copies). Any where goes with any what. A point has a place, a turn, a size and its number in the order.
- **B. Like shapes, points are a description** (`LookPoints` records in Evaluation, compared by value) that Rendering works out, because only
  Rendering knows a text's or a path's outline. Screen and print use the same code.
- **C. Vector in, vector out.** Copies of shapes print as paths in their colour's own ink. Only copies of pictures print as pictures.
- **D. No formulas per point.** Blender's fields are powerful and hard to learn. One node, **Vary points**, covers size, turn and
  place, by chance, by order or by a picture. If that isn't enough, a real card will show us what is missing.
- **E. At most 2,000 points** from a node, so a wrong number can't freeze the app. Over it, the node gives the first 2,000
  and says so in the panel.

## The nodes
Port colour for **Points**: its own, apart from the seven there are, and told apart by colour-blind people too.

| Node | Does |
|---|---|
| **Along an edge** `points.edge` | Points along a shape's outline, by Count or Spacing (evened out so there is no short gap), moved in or out, turned to follow it. Optional: always one on each corner |
| **Around a circle** `points.circle` | Count, Radius, Start, Sweep; facing outwards or upright |
| **Grid** `points.grid` | Across and down, over the layer's box, optionally every other row shifted |
| **Scatter** `points.scatter` | Inside a shape, by Count, at least Apart from each other; Seed, Per card |
| **Vary points** `points.vary` | Size, Turn and Move, each from–to, *by chance*, *in order*, or *by a picture's brightness* there |
| **Copy shape** `shape.copies` | A shape at every point, as one shape |
| **Fill copies** `shape.fill-copies` | A shape at every point, each in a colour from a row of colours, *in turn*, *by chance* or *blended in order*. Still vector |
| **Colours** `value.colours` | A row of colours, for several nodes to share |
| **Copy picture** `picture.copies` | A picture at every point; the layer itself, if wired from Layer |
| **Make shape** `shape.make` | *Circle, rectangle, polygon, star, drop, ray*: Size, Sides, Inner. Something to copy |
| **Transform shape** `shape.transform` | Scale, Turn, Mirror, move |
| **Roughen** `shape.roughen` | A torn or hand-cut outline: Amount, Size, Seed, Per card. Still vector |
| **Dashes** `shape.dashes` | The outline as dashes: Dash, Gap, Width, ends |

A points wire's preview shows its points as small ticks over the faint layer, pointing the way they are turned.

**Counts from cards:** a Count takes the whole number nearest to its input; zero or less is no points, and a card field without a number passes
through as ever. Wire **Card field → Number** into **Count**, and that's a card's cost in stars.

## The ready-made effects and their recipe cards
| Effect | On the group | Its card shows |
|---|---|---|
| **Studs** | Size, Spacing, Inset, On corners, Colour, Shared light | A shield with studs round its rim |
| **Sunburst** | Rays, Colour, Opacity, Spread, Turn | A compass rose |
| **Scatter** | Mark, Count, Size and the smallest, Colours, Seed, Per card, Show layer | A tree in autumn |
| **Count** | Number (wire a card field), Mark, Layout, Size, Radius, Colour | Three cards in one picture, with 3, 7 and 12 stars |
| **Rough edge** | Amount, Size, Rim and its colour, Seed, Per card | A treasure map |
| **Dashes** | Dash, Gap, Width, Inset, Colour, Show layer | A flight path to an X |

The cards follow the rules of the [recipe cards](nodes-materials.md#the-recipe-cards): show, don't tell; the recipe step by step on
the back. **Count** should appear on more than one real card with different values of a field, so that stepping through
**Preview with** shows it change.

## Steps
1. ✅ **Read first**, and mark each step below ✅ with a line on how it went as it lands.
2. ✅ **Points on the wire:** the port type, `LookPoints`, evaluation, previews. This goes in **format 19** with the materials batch, which no release has
   written yet; extend its migration and golden files rather than adding a format 20. **ADR 0061**: why points are described rather than
   worked out early, the cap, and no fields.
   *Done. Rows of colours travel on wires too, so that a ready-made effect can have one among its settings and two nodes can share one; Colours is the node that holds one.*
3. ✅ **A thin slice first:** Along an edge → Copy shape → Fill shape, on the canvas, in a thumbnail and as a path in the PDF. Then widen.
   *Done, with Make shape for something to copy. An outline is walked as Hammock's own short lines rather than Skia's lengths, so points start at the top middle whichever way
   a shape was drawn. Points can also be shifted along by part of a gap, to go between others. Make shape has a leaf as well, which the tree in autumn needs.*
4. ✅ **The rest of the nodes**, each with a golden picture, help text and suggestions.
   *Done, and Switch and Choose for points and for rows of colours came with them. A Grid can also keep a set distance instead of spreading over the layer. Roughened tips
   are torn off where their two sides would cross, or specks would be left.*
5. ✅ **Print:** `EffectParts`, `CardPainter`, `InkProof` and `InkUse` treat Fill copies as they do Fill shape. Tests look into the PDF for paths in the
   right inks and no picture, and compare the PDF with the screen.
   *Done. A copied outline is in the file once, however many copies and cards use it. A layer cut to a shape is now cut in vectors as well, which Rough edge needs:
   before, any mask made the whole layer a picture. 2,000 copies take 30 to 130 ms at 300 ppi; 2,000 large copies of a picture take a second and a half.*
6. ✅ **The six effects and their cards**, compared with the sketches.
   *Done. All six print as vectors in their colour's ink. An effect that follows the layer's outline is wired to it by itself when it is added, or to the torn edge before it.
   Grown on the way: Studs also puts one on each corner; Scatter and Count have a choice of mark; Rough edge has a paler rim, as torn paper does, and passes its outline on;
   Scatter and Dashes can leave the layer out. Count comes on three real cards, with 7, 5 and 10 stars in front. The Inner glow card is now a jellyfish, for the
   crystals looked flat; its glow is there at a glance.*
7. ✅ **The guide**, *What's new* and the recipe cards page. Then the pull request, for both parts.
   *Done, with a section on points and copies and one on letting a card set the count. Taking its pictures from the app showed that the previews on the wires were
   wrong for a layer inside a group with a look; that is fixed.*

## Watch for
- **Speed:** don't join 2,000 copies with path operations; draw or write them as they are. Overlapping copies in one see-through colour must still look like
  one shape, on screen and in print alike. A 2,000-point look must stay workable on the canvas (ADR 0050).
- **File size:** repeated copies should be one form used many times in the PDF where that is smaller.
- **Reach:** points may lie well outside the layer. `EffectMeasure` must bound them without working out the outline, and never too tightly.
- **Same every time:** scattering must give the same points at every zoom and on every system. Compute in points, not pixels, and in a fixed order.
  When Count goes up, earlier points stay where they are, so a slider doesn't make everything jump.
- **Steering by a picture** needs pixels: sample at a fixed resolution, not the screen's, or print will differ from the canvas.
- **Edges with holes and several pieces** (letters!): share the count by length, and follow each piece.

## Not in this batch
Formulas per point, copying whole layers or symbols by reference, simulation, lines grown between points, turning a result into editable paths
on the canvas. The last is the likeliest to be wanted next.
