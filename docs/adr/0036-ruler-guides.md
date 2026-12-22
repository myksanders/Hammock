# 0036. Ruler guides

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
The canvas batch (`docs/plans/canvas-batch.md`, step 4) adds rulers to the Design canvas and guides dragged out of
them, as in Illustrator and InDesign. Two questions needed an answer: where guides are kept, and where the switches
for showing rulers, showing guides and locking guides are kept.

## Decision
**Guides belong to the template.** A template holds a list of guides (`Template.Guides`): each runs up and down or
across the card, at a length from the trim's left or top edge, the same origin the panels measure X and Y from. They
are part of designing the template, so they are saved with it, undone like any other edit (Add guide, Move guide,
Remove guide) and travel with the project. They never print: rendering ignores them.

The file holds them as `"guides": [{ "axis": "vertical", "at": "5mm" }]` on the template, left out when there are none.
That is format 12, migrated from 11 with nothing to change (`AddGuidesAndMidpoints`; format 12 also carries gradient midpoints, ADR 0037).

**Showing and locking are the person's view settings**, not the template's: View → Rulers, Guides and Lock Guides are
kept in the preferences file (`UserPreferences`), as the artboard's look is, and are the same for every project.
Hidden guides can't be picked and nothing snaps to them; locked guides show and snap, but clicks pass through them.

**Behaviour, as Illustrator's.** A guide dragged out of the top ruler runs across; out of the left ruler, up and
down. Dragged back onto a ruler, it goes. It snaps to the card's edges, centre lines and layers while being dragged,
and otherwise lands on the nearest tenth of a millimetre, so rulers and files read cleanly. The selection tools pick
a guide up before the layers under it (locking guides stops that), except from inside the selection, so a layer
snapped to a guide can still be dragged by its edge. Layers moved on the canvas snap to guides that show.

Rulers count millimetres, as every panel does; Hammock has no project units yet.

## Consequences
- Format 12. Older Hammocks can't open a project once it is saved with guides, as with every format change.
- Guides are per template: a guide drawn on one template isn't on another. Shared guides, if wanted, would be a
  later decision.
- When Hammock gains project units, the rulers follow them; the file keeps lengths with their units either way.
