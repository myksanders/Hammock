# 0019. Swatches shared by templates; project format 3; how drawing edits paths, paint and masks

- **Status:** Accepted
- **Date:** 2026-12-20

## Context
Step 4 of `docs/plans/phase-2.md` makes the canvas a drawing tool, because the lead will draw the card frame
in Hammock (decision F). Three things needed deciding:
- A frame repeats a few colours in many places and across templates (units and spells share a gold). Changing
  that gold must be one change, not a hunt through layers.
- Paths need editing: points added, moved and removed, curve handles pulled. Where does that logic live, and
  what does resizing a path do to its outline?
- Fill, outline, gradients and clipping masks should behave as a designer used to Illustrator expects
  (decision J), without the model turning into Illustrator's.

## Decision
**Swatches are named colours that belong to the project.** `Project.Swatches` is an ordered list of
`Swatch(Id, Name, Colour)`. A layer uses one through `SwatchColour(SwatchId)`, a `Colour` like any other,
so it can appear anywhere a colour can: fills, outlines, gradient stops, text and variant rules.
- Names are required, trimmed and unique (ignoring case); a swatch's colour may not itself be a swatch.
- **Evaluation resolves swatches** (`CardEvaluator` maps every colour through `Project.Resolve` before
  drawing), so the renderer and the PDF writer never see them, and recolouring a swatch recolours every card.
- **Deleting a swatch keeps the look:** every layer that used it gets its colour instead, in the same undo
  step. A swatch can never dangle; the validator refuses a template that names a missing one.
- Swatch edits are project changes (`ChangeSet.SwatchesChanged`), undone and summarised like set changes.

**Project format 3** adds `"swatches": [{ "id", "name", "colour" }]` to `project.json`, written only when
there are any. A colour in a template may be `{ "swatch": "<id>" }`. The migration from format 2 has nothing
to change; golden files for format 3 sit beside those for 1 and 2 (ADR 0012).

**Path editing is pure functions in Services.** `PathEdits` turns a `PathGeometry` into anchors (a point and
its two handles) and back, and adds, moves and deletes anchors. Adding a point splits the curve where it was
clicked without changing its shape. A smooth point's opposite handle follows the one being dragged, keeping
its own length; Alt breaks the pair. `DesignSession` drives the pen (P) and direct selection (A) with these,
and each gesture is one undo step.

**Resizing a path moves its points; it doesn't scale the layer.** A rectangle or ellipse resizes by its
width and height, and a path now does the same through its points, so its transform keeps a scale of 1 and
its outline keeps its width. (A scaled transform would make the outline grow with the shape.)

**Paint follows Illustrator where the model allows:**
- A fill is none, a colour, or a linear or radial gradient fitted to the shape's box. A linear gradient's
  angle turns anticlockwise from left-to-right, as in Illustrator. A new gradient runs from the shape's
  colour to black (to white when the shape is black), so it shows at once.
- Colours are typed as CMYK inks (`0 20 80 10`, decision K), `#RRGGBB`, or a swatch's name.
- **Clipping mask (Ctrl+7):** the topmost selected layer must be a shape. It becomes the group's first
  child (where ADR 0017 keeps the mask) and loses its fill and outline, as in Illustrator. A fill or outline
  given to it later draws beneath the clipped layers. Release (Ctrl+Alt+7) puts it back on top.

## Consequences
- One change to a swatch reaches every template and card; the frame's colours are defined once.
- The renderer, thumbnails and PDF need nothing new for swatches.
- Old projects open unchanged; Hammock 0.3 cannot open a format 3 project, as with every format change.
- Path editing is tested without a window, like the rest of the canvas logic.
- A mask's paint draws under its contents, where Illustrator draws its outline on top. If that matters for
  frames, a later step can draw a mask's outline last.
- Swatches are flat colours. Gradient swatches and tints of a swatch can come later without changing how
  existing swatches are stored.
