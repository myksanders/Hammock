# Outlines, blend modes, crisp pixels, and the pen

> Status: **approved** by the lead, 2026-12-24, with A, B and C as proposed; parts 1 to 3 are built (ADR 0051). The lead compared Hammock with cards saved from other games: outlined words and
> layer blend modes come up again and again, crisp pixel art now and then. After those three, the pen: "I literally
> just want the pen tool from Illustrator, especially when editing shapes."

Two releases: **0.17** (parts 1 to 3, which share one change of project format) and **0.18** (part 4). A template for
each card type (sagas, split cards) follows; the model can already hold it (`CardSet.TemplateRules`), the app can't
set it.

## 1. Outlines
Two needs, two places:

- **Text gets an outline** in the panel where shapes have theirs: colour, thickness, corners. It is drawn **behind** the
  letters, so a thick one never eats into them, and overlapping letters don't show each other's edges.
  - Colour can come from a card field, and from variant rules, as a shape's outline can.
  - Prints as vectors in the colour's own inks. Symbols in the text get no outline at first.
- **An Outline effect** in Add node, for cut-out art: it follows the picture's see-through edge (Photoshop's Stroke).
  Settings: Colour, Opacity, Size. Built as two effects, **Outline** (outside, behind the layer) and **Inner outline**, in
  place of a Position setting. Built from existing nodes; in print it is a
  picture at the setup's resolution, in the colour's own inks where it is one colour.
- Preflight warns when an outline is too thin to print.

## 2. Blend modes for layers
- A **Blend** list beside Opacity, for every layer, group and folder: how it mixes with what is beneath it. The
  sixteen modes Illustrator and PDF share: Normal; Darken, Multiply, Colour burn; Lighten, Screen, Colour dodge; Overlay, Soft
  light, Hard light; Difference, Exclusion; Hue, Saturation, Colour, Luminosity.
- A layer with a look blends as a whole, look and all.
- A group left at Normal and 100 % lets the layers in it blend with what's under the group; any other mode or opacity
  blends the group as one. That is how groups draw today.
- **On screen:** the card is blended by itself, so the pasteboard colour never shows through. Over bare paper a layer
  keeps its colour, as on a PDF page.
- **In print:** PDF has these modes, so layers stay vectors. The catch: a print PDF mixes in CMYK and the screen in RGB,
  so some modes come out differently (Screen and Difference most). Soft proof should show the printed result; if it
  can't match closely, preflight names the layers. This is measured before the rest is built.
- Needs an ADR.

## 3. Crisp pixels
- **Scaling: Smooth or Pixel art** on placed pictures and card art frames. Pixel art keeps hard edges when enlarged;
  when made smaller than its pixels (thumbnails) it is still smoothed, or it would sparkle.
- In print, small pixel art is enlarged by whole steps first, so no printer's software can soften it.
- Its low-resolution warning is dropped: big pixels are the point.

## 4. The pen, as Illustrator's
Read from the code, what differs today:

| Illustrator | Hammock now |
|---|---|
| The line to the pointer previews the **curve** you're about to make | Always a straight dashed line |
| Ctrl+Z while drawing takes back the last point | Undoes the change **before** the path; the path stays |
| Ctrl while drawing adjusts points already placed, then drawing goes on | Ctrl-click ends the path |
| The pen adds and deletes points on **any** selected path | Only with exactly one path selected |
| The pen works on rectangles and ellipses at once | It starts a new path on top; direct selection asks first |
| Alt over a line with the pen bends it | Adds a point |
| Delete removes a point **and its lines**, opening the path | Closes the gap with a new line |
| Clicking a line picks that line, and Delete removes it | Picks its two end points |
| +, −, Shift+C and C: add, delete, convert, scissors | Only within the pen, or not at all |
| Control bar: to corner, to smooth, cut here; X and Y of a point | None |

Steps:
1. **Drawing:** the curve preview, Ctrl+Z point by point (and redo), Delete takes back the last point, Ctrl adjusts
   the path in hand.
2. **Editing shapes:** the pen and direct selection work straight on rectangles and ellipses, with no question; one Undo
   brings the live shape back. The question and its preference go. Several selected paths work at once.
3. **Points and lines:** Delete opens the path; the pen's **−** still removes a point and keeps the path whole. Lines can
   be picked, deleted, and bent with Alt.
4. **The other tools:** Add (+), Delete (−), Anchor Point (Shift+C) and Scissors (C), in a fly-out under the pen.
5. **Point controls** in Properties while points are picked: to corner, to smooth, cut here, X and Y. Points
   and handles light up under the pointer.

Not included: Pathfinder and Shape Builder, live corner widgets, the Curvature and Pencil tools. Each can follow.

Each row becomes a test before it is fixed, and the lead tries each step on a real shape.

## Order
1. Measure blend modes, screen against print, and write the ADR.
2. Project format 16: text outline, blend mode, picture scaling; migration and golden files together.
3. Text outlines, then the Outline effect.
4. Blend modes on screen, in print, in soft proof and preflight.
5. Crisp pixels. Release **0.17**.
6. The pen, steps 1 to 5. Release **0.18**. Built as ADR 0052 describes.

Every step brings its tests, golden pictures where drawing changes, and the user guide.

## Decisions for the lead
- **A.** An outline sits behind the letters (proposed), rather than centred on their edge as Illustrator's stroke is.
- **B.** Delete opens the path, as in Illustrator (proposed). It changes what Delete does today.
- **C.** Shapes become paths without asking (proposed).
