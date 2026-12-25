# 0055. Symmetrical paths: one side is kept, the other worked out

- **Status:** Accepted
- **Date:** 2026-12-25

## Context
The lead wants to draw symmetrical shapes, and to reflect a shape across the card. In Illustrator that is a copy, a flip and a join,
and the two sides drift apart with the next edit. Sculpting and drawing apps have a mirror mode instead: an axis that stays on.

## Decision
- **A symmetrical path holds one side and its axes** (`PathLayer.Mirror`, a `PathMirror` with an upright axis, a level one or both, in the
  layer's own space). `PathLayer.Outline` is the whole shape, worked out whenever it is drawn or measured. Lengths are whole numbers, so
  the reflection is exact. The other choice, both sides stored and each edit made twice, can go wrong in any edit that
  forgets the second half.
- **An open side that ends on the axis meets its reflection there.** With both ends on it the shape is closed. With both axes a quarter
  makes the whole. A side that never touches the axis has a twin. Reflections are drawn the same way round as the original, so
  overlapping ones never cut holes.
- **Every tool works on either side.** A press on the other side is reflected onto the side that is held, for as long as the button is
  down. The editing code only ever sees the one side.
- **The shape stays whole while it is edited.** Points can't cross the axis, and the ends on it slide along it. Opening the shape takes
  Delete, on purpose.
- **Turning symmetry on cuts the path at the axis and keeps the side that reaches furthest from it; turning it off leaves what shows as ordinary
  points.** The axis starts in the middle of the card, where most frames want it. A shape beside it is left whole and
  gets a twin, so nothing is lost by trying.
- **Reflecting is separate** (`Reflection`): shapes are reflected in their points and gradients, not with a negative scale. A look is
  lit in the layer's own space, so a negative scale would light a reflected bevel from the wrong side. Pictures and art do
  flip by scale. Text moves and stays readable.

## Consequences
- Project format 17: a path may have `"mirror": { "x": …, "y": … }`. Older projects open unchanged; Hammock before 0.19 can't open a project
  saved with this one.
- Rendering, print, looks and export needed no change: they draw `Outline`.
- Symmetry is for paths. Symmetrical groups, or turning copies round a centre, would be another feature.
- A gradient runs across the whole shape and isn't reflected.
