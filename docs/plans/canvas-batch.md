# The canvas batch: between 0.10 and Phase 4

> Status: **in progress**, from 2026-12-22. The lead chose to do this before Phase 4 (Print). It gathers the
> canvas items from the lead's 0.9.0 notes (`docs/plans/polish-0.10.md`, decisions Q and T). It ships as 0.11.

## Steps
1. ✅ **The pasteboard.** Layers outside the card show faded around it on the Design canvas (35%) and can be
   selected and dragged back. Export, the gallery, the card window and print still stop at the bleed. A template
   with nothing outside is drawn once, as before.
2. **Isolation mode.** Double-click a group or folder to work inside it: the rest of the template fades and can't
   be selected, a path across the top of the canvas shows where you are (Template › Group › Inner group), and
   Esc or a double-click outside steps back out. New layers go into the group you're in.
3. **Rulers and guides.** Rulers along the top and left of the canvas, in the project's units. Drag from a ruler to
   place a guide; drag it back to remove it. Guides belong to the template (a file format change) and layers
   snap to them. View menu: show or hide rulers and guides, lock guides.
4. **Smart snapping.** While moving or resizing, Hammock shows the distance to nearby layers, and snaps to equal
   spacing between neighbours and to matching widths and heights, as Figma does, with the measurements drawn on
   the canvas.
5. **Smart selection** (decision T). When the selected layers are evenly spaced in a row or column, handles
   appear in the gaps: drag one to change every gap at once, or type the spacing in Properties. Dragging a layer's
   centre dot swaps it with its neighbour, keeping the spacing.
6. **Gradients on the canvas.** With a gradient-filled layer selected (and the gradient tool or the Fill panel's
   gradient open), drag its start and end, and its stops along the line; drag the small diamonds between stops to
   move where colours meet. Radial gradients show their centre and radius.
7. **Live shapes to paths.** Direct Selection on a rectangle or ellipse asks once whether to turn it into a path,
   so its points can be moved. Live shapes stay live otherwise, since their size and corner radius can follow card
   data. Object menu: Convert to path.
8. **Type → Create Outlines.** A text frame of fixed words becomes paths (one per colour, grouped), for lettering
   such as a logo, which can then be a symbol. Frames that show card data can't be outlined (their words change
   per card) and say so. Phase 4's PDF needs the same glyph outlines.
9. **Editing symbols in place** (decision Q). Double-click a drawn symbol in the Symbols panel: it opens alone on
   its own artboard in the Design canvas, in isolation mode, with every tool. Every card that shows it updates.
   A picture symbol (from a PNG or similar) can be replaced from a file, not drawn on.

## Choices made along the way
- The pasteboard fades to 35%, enough to find and grab, plainly not printed. Illustrator shows it at full
  strength; Figma hides it. If the lead wants it stronger or weaker, it's one number.
