# The canvas batch: between 0.10 and Phase 4

> Status: **in progress**, from 2026-12-22. The lead chose to do this before Phase 4 (Print). It gathers the
> canvas items from the lead's 0.9.0 notes (`docs/plans/polish-0.10.md`, decisions Q and T), with the lead's
> additions of 2026-12-22 (shapes in isolation, the pen as in Illustrator, points snapping to points). It ships
> as 0.11.

## Steps
1. ✅ **The pasteboard.** Layers outside the card show faded around it on the Design canvas (35%) and can be
   selected and dragged back. Export, the gallery, the card window and print still stop at the bleed. A template
   with nothing outside is drawn once, as before.
2. ✅ **Isolation mode.** Double-click a group or folder to work inside it: the rest of the template fades and can't
   be selected, a path across the top of the canvas shows where you are (Template › Group › Inner group), and
   Esc or a double-click outside steps back out. New layers go into the group you're in. **Double-clicking a
   shape or path enters isolation for that shape**, alone and selected, as in Illustrator (the lead, 2026-12-22);
   the tool stays the same, and A edits its points. Choosing a layer outside in the Layers panel leaves. Text
   frames aren't isolated: a double-click types in them, so text inside a group takes two double-clicks.
3. ✅ **The pen and direct selection, the Illustrator way** (the lead, 2026-12-22: "our shape editing tools are
   analog to the pen tool in Illustrator"). What Hammock's pen already does stays; added:
   - **Shift** keeps a new point, and a handle being dragged, to 45° steps.
   - **Alt while dragging out a new point's handles** breaks them, so the next curve turns sharply (a cusp).
   - **Clicking the last point** after a smooth one drops its outgoing handle, so the next segment starts straight.
   - **Space while dragging a new point** moves the point itself instead of its handles.
   - **Alt with the pen on a point** converts it: a click makes a smooth point a corner, a drag pulls handles out
     of a corner (Illustrator's Anchor Point tool).
   - **Clicking the end point of an open path** with the pen carries the path on from there; closing onto another
     open path's end joins the two. **Join** joins two selected end points or closes an open path. (Illustrator's
     Ctrl+J is Join, but Hammock's Ctrl+J is Duplicate, as in Photoshop: the lead to choose.)
   - **Ctrl held** with the pen switches to direct selection for as long as it's held.
   - The pen's pointer shows what a click will do: start, add (+), delete (−), close (○), continue, convert.
   - **Direct selection** takes several points: Shift+click and marquee add points, from several paths too; the
     arrow keys nudge them; Delete removes them; dragging moves them together.
4. ✅ **Rulers and guides.** Rulers along the top and left of the canvas, in the project's units. Drag from a ruler to
   place a guide; drag it back to remove it. Guides belong to the template (a file format change) and layers
   snap to them. View menu: show or hide rulers and guides, lock guides.
   Done as ADR 0036 (format 12). Rulers count millimetres, as every panel does: Hammock has no project units yet.
   Show, hide and lock are the person's preferences, not the template's.
5. ✅ **Smart snapping.** While moving or resizing, Hammock shows the distance to nearby layers, and snaps to equal
   spacing between neighbours and to matching widths and heights, as Figma does, with the measurements drawn on
   the canvas. **Points snap to points:** a point being placed with the pen or dragged lines up vertically or
   horizontally with the other points of the path (and of other paths near it), with a guide line showing, so
   straight lines come easily (the lead, 2026-12-22).
   Choices made: equal spacing wins over lining up with a layer further off; points snap to points and ruler guides
   only (the card's own lines pulled points drawn near the trim); resizing snaps only layers square to the card.
6. ✅ **Smart selection** (decision T). When the selected layers are evenly spaced in a row or column, handles
   appear in the gaps: drag one to change every gap at once, or type the spacing in Properties. Dragging a layer's
   centre dot swaps it with its neighbour, keeping the spacing.
7. ✅ **Gradients on the canvas.** With a gradient-filled layer selected (and the gradient tool or the Fill panel's
   gradient open), drag its start and end, and its stops along the line; drag the small diamonds between stops to
   move where colours meet. Radial gradients show their centre and radius.
   *Done as a Gradient tool (G), as Illustrator's; the handles show with that tool only. Midpoints are new, in
   format 12 (ADR 0037).*
8. ✅ **Live shapes to paths.** Direct Selection on a rectangle or ellipse asks once whether to turn it into a path,
   so its points can be moved. Live shapes stay live otherwise, since their size and corner radius can follow card
   data. Object menu: Convert to path.
   *Done as Illustrator's: direct selection shows a selected live shape's points, and pressing one asks (with
   "Convert, and don't ask again", undone in Preferences). The menu item is in the layer menu, beside Join. The path
   keeps the layer's id, so bindings, rules and show conditions carry on.*
9. ✅ **Type → Create Outlines.** A text frame of fixed words becomes paths (one per colour, grouped), for lettering
   such as a logo, which can then be a symbol. Frames that show card data can't be outlined (their words change
   per card) and say so. Phase 4's PDF needs the same glyph outlines.
   *Done as Create Outlines in the layer menu (Ctrl+Shift+O). The group keeps the frame's id, so show conditions
   and opacity links carry on. Also refused, with a message: a colour from card data, a missing font, words that
   don't fit, and symbols in the text (symbols could follow later as copies of their art).*
10. ✅ **Editing symbols in place** (decision Q). Double-click a drawn symbol in the Symbols panel: it opens alone on
   its own artboard in the Design canvas, in isolation mode, with every tool. Every card that shows it updates.
   A picture symbol (from a PNG or similar) can be replaced from a file, not drawn on.
   *Done (ADR 0038): the canvas edits a symbol through a template-shaped view of it, so every tool and panel works
   unchanged. Esc, a double-click on nothing or the template's step on the isolation bar goes back. Replacing a
   picture symbol also takes an SVG, which makes it a drawn symbol.*

## Choices made along the way
- The pasteboard fades to 35%, enough to find and grab, plainly not printed. Illustrator shows it at full
  strength; Figma hides it. If the lead wants it stronger or weaker, it's one number.
