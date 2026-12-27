# 0061. Points and copies: geometry in looks

- **Status:** Accepted
- **Date:** 2026-12-27

## Context
The [geometry nodes](../plans/nodes-geometry.md) make many from one: studs along a frame, rays round a sun, as many stars as a card says. A look graph (ADR 0044) had
pictures, which are pixels, and shapes, which are descriptions of outlines that stay vectors to the PDF (ADR 0047). Neither says *where* to put things.

## Decision
- **Points are a kind of wire of their own** (`PortType.Points`). Some nodes say where, others put something there, and any where goes with any what. A point has a
  place, a turn, a size and its number in the order.
- **Points are a description** (`LookPoints` in Evaluation, compared by value), worked out by Rendering (`LookPlaces`). Only Rendering knows where a text's or a
  path's outline runs, so a node can't know its points when the graph is worked out. As a description they also travel through the caches that compare looks by
  value: the canvas, the thumbnails and print already knew when nothing had changed. They are worked out in the layer's points, in a fixed order and without
  asking for a resolution, so every zoom and the PDF have the same ones.
- **One rule for how a copy is held:** the middle of the layer's own box lands on the point. Shapes made from nothing are in that middle, so they are held by theirs, and
  *Transform shape* moves one off its point.
- **Copies are laid side by side, never joined.** Joining two thousand outlines takes seconds. Drawn in one path, all going the same way round, they fill as one shape where they
  overlap, see-through colours included. So a shape is first turned to go one way round (`LookShapes.Forward`).
- **At most 2,000 points.** Past it a node gives the first 2,000 and says so, rather than freezing the app or giving none. This is the first problem a node reports while still
  doing its work (`INodeInputs.Note`).
- **No formulas per point.** Blender's fields can do anything and take a long time to learn. *Vary points* covers size, turn and place, by chance, in order or by a
  picture. If it isn't enough, a real card will show what is missing.
- **How far things reach is worked out from the descriptions alone** (`ShapeMeasure`), without any outline: at times too far, never too short.
- It belongs to **project format 19** and **recipe format 3** (ADR 0059), which no release has written yet. A recipe is written in format 3 only if a group in it has a
  port of a new type.

## Consequences
- Everything that takes a shape works on a set of copies: they can be cut, outlined, filled and printed in an ink.
- Nodes that need the joined outline of overlapping copies (*Offset*, *Combine*) join them then, which is slow for thousands.
- A point's place isn't known to the graph, so no node can calculate with it.
