# 0052. The pen, as Illustrator's

- **Status:** Accepted
- **Date:** 2026-12-25

## Context
The lead asked for Illustrator's pen, "especially when editing shapes". Hammock's drew well enough but broke habits: a question
before a rectangle's point could move, undo that skipped past the path being drawn, a Delete key that closed the gap it left,
and no Scissors or Anchor Point tool.

## Decision
- **Rectangles and ellipses are edited like paths, with no question.** They show the points of the path they would become. The
  first edit makes that path and changes it in one undo step, so undo restores the live shape. Picking a point changes nothing,
  nor does a click that shakes by up to two pixels, and moving all of a shape's points moves the live shape. The question and its preference
  are gone; an old preferences file that still has the setting is read as before.
- **Undo belongs to the pen while it draws.** The path in hand isn't in the project until it is finished, so the pen keeps
  its own steps, and the Edit menu offers those. A finished path is one step of the project's undo.
- **Delete removes a point with its lines, and a line can be picked and deleted.** Removing a point and keeping the path whole
  is the pen's −, the Remove point tool, or Remove in Properties.
- **Pieces become layers.** When the Scissors or Delete part an open path, each further piece is a copy of the layer just above it,
  with the same look, links and rules, as Illustrator makes separate paths. A path of several figures, or one that
  masks a group, keeps its pieces in one layer: apart, holes would fill and masks would break.
- **Tools under the pen** (Add point, Remove point, Anchor point, Scissors) work on any path in reach, and share what is picked with
  direct selection.

## Consequences
- A rectangle can become a path by a stray drag of a point; undo is the way back.
- A look that reads a rectangle's **Corner radius** finds none once it is a path, as with Convert to Path before.
- No change to the project format.
- Not included: Pathfinder, Shape Builder, corner widgets, Curvature and Pencil.
