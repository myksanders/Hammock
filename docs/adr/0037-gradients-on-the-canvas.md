# 0037. Gradients on the canvas, and gradient midpoints

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
The canvas batch (`docs/plans/canvas-batch.md`, step 7) lets gradients be shaped on the card, as Illustrator's
Gradient tool does, rather than only by angle and stop percentages in the Fill panel. Illustrator's annotator has
one thing Hammock's gradients couldn't hold: a **midpoint** between each two colours, the diamond that says where the
two are half and half. Without it the lead can't set how quickly one colour gives way to the next.

## Decision
**A Gradient tool (G)**, as Illustrator's. With one shape selected whose fill is a gradient, the tool shows its
line on the card: a round start (a radial gradient's centre, its edge dashed round it), a square end, a square in
each colour along the line and a diamond at each midpoint. Drag an end to move it (Shift: 45° steps; on a radial
gradient the end sets the radius); a colour to slide it between its neighbours; a colour well off the line to take
it away (never below two); a diamond to slide the midpoint. Dragging across a shape draws its gradient anew from
there to there: a radial one stays radial, anything else becomes linear, keeping its colours or starting from the
shape's own. A click only selects. Each drag is one undo step, "Edit gradient". The selection's resize grips hide
while the tool is on: they sat on the gradient's ends and the tool doesn't resize.

**Midpoints are part of a gradient stop.** `GradientStop.Midpoint` is the fraction of the way to the next stop where
the two colours are half and half; halfway (0.5) is an even blend, as every gradient was until now. As in
Illustrator, it can't go nearer a colour than 13%, and the last stop's is ignored. The blend from one colour to the
next follows `b(t) = t^(log ½ / log m)`, which is even at m = ½ and half and half at m; Skia blends only in straight
lines, so the renderer draws an off-centre midpoint as twelve extra stops along that curve. Exports that use the
same renderer (PNG, and the PDF to come) get the same picture.

The file holds a midpoint as `"midpoint": 0.3` on the stop, left out when halfway. It shares format 12 with ruler
guides (ADR 0036): neither has been released, so one format step covers both, migrated from 11 with nothing to
change (`AddGuidesAndMidpoints`).

## Consequences
- Format 12, as ADR 0036 says.
- Twelve stops per off-centre midpoint is an approximation: at card sizes the steps are far below what eyes or print
  can see. If a future PDF export writes gradients natively rather than through Skia, it needs its own way to carry
  midpoints (PDF's type 3 stitching functions can hold the same curve as exponential pieces).
- The Fill panel still edits angle, positions and colours; it keeps each stop's opacity and midpoint when they are
  typed over.
