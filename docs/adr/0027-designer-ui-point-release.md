# 0027. The designer's controls: number boxes, the colour picker, card data where the property lives, layer folders and Show only when (project format 7)

- **Status:** Accepted
- **Date:** 2026-12-20

## Context
After trying v0.5.0 the lead (a graphic designer who works in Adobe's apps) set out how the designer's controls
should behave, and named three problems (2026-12-20):
- The "From card data" panel made no sense to a designer: "Show when *Card Name*, Opacity *#*, Text colour *Type*"
  read as a form, not as design. A more direct metaphor was needed.
- The swatches' right-click menu showed Rename, Change colour and Delete, but none could be chosen.
- Putting a field such as Rules into a text frame needed the user guide.

The rules: number boxes change by dragging (up and down; a preference for left and right), a click always lets you
type, the arrow keys step, Shift steps bigger and Alt finer. A swatch or colour chip opens a colour picker modelled
on Adobe's, with the project's swatches and the hex and CMYK values in it. Layers can be created, renamed,
duplicated and deleted, dragged to reorder, and have a right-click menu and a delete button on their row (undoable).
Layers can be kept in folders: hiding a folder hides what is in it, locking it locks what is in it, and card data
can show and hide folders. Of three ways to bring card data to the layers, the lead chose **"data where the property
lives"**: a list of the fields (with the preview card's values) dragged onto layers, a "Colour by field" page in the
colour picker, and "Show only when Rarity is Rare" in the layer menu. The old panel goes.

## Decision
**Context menus.** A context menu opens in a popup outside the window's visual tree, so `$parent[...]` bindings in
it find nothing and its items stay disabled: that was the swatch menu's fault, and the template and set menus had
it too. Menu items bind to commands on their own row (`SwatchRow`) or on the list's view model acting on the
selected item. An architecture test refuses `$parent` inside a `ContextMenu`.

**Number boxes** (`NumberBox`, a `TextBox`). Pressing and dragging more than 3 px scrubs the first number in the box,
keeping its unit (`NumberText`); a click without a drag selects the text for typing. Up and Down step while typing.
Shift steps ten times as far, Alt a tenth. Each box has a step, a minimum and a maximum. A drag is **one undo step**,
however many values it passes through: `Document.MergeEdits` gathers ordinary edits into one gesture, and the
designer opens and closes it around the drag. The preference *Number boxes drag* (up and down, or left and right)
reaches every box through an inherited property, dialogs included.

**The colour picker** (`ColourPickerViewModel`, `ColourPickerWindow`) follows Photoshop and Illustrator: a
saturation–brightness square beside a hue strip, the new and current colours (clicking the current one goes back
to it), H S B, R G B, `#` hex and C M Y K boxes that all follow each other, and the project's swatches with *Add to
swatches*. What it gives back keeps the kind of colour the designer worked in: CMYK when inks were typed, a swatch
when one was chosen, otherwise RGB in the starting colour's space. Every colour chip opens it (fill, outline, text,
gradient stops, swatches). For a layer's fill, outline or text colour it has a second page, **Colour by field**: pick
a field, see each value with the colour it gives and the cards that have it (values that name no colour are marked),
and OK binds the property to that field, with the colour as the layer's own for cards whose value names none. The
colour and the binding are one undo step.

**Card data where the property lives.** The From card data panel is gone. Under a property that comes from a field
the designer shows "From *Element*", the preview card's problem if it has one (an empty field, a value that names no
colour) and a button to stop using the field. The **Card data** panel lists the fields with the preview card's
values. A field dragged onto a layer, on the card or in the layers panel, opens a menu of what it can do there: show
its words or add them to a text frame's words, give the fill, outline or text colour (text and choice fields) or the
opacity (number fields), or show the layer only when the field has a value or is one of its choices. Dropped on an
empty part of the card it makes a text frame showing it. A click adds it to the selected text frame's words, and the
Text panel has a button that puts a field where the cursor is.

**Show only when.** A layer's visibility from card data was a binding ("Show when", ADR 0025) that could only test
whether a field had a value. It becomes a **show condition**: a `Condition`, as variant rules use (ADR 0017), per
layer (`Template.ShowConditions`). The layer, folder or group shows only on cards that meet it; its eye in the
layers panel still hides it everywhere, and variant rules apply after it, so a rule can still show or hide it. The
layer menu's *Show only when…* asks for the conditions with the same rows as the rules editor (`ClauseEditor`,
`IConditionEditor`), says how many of the template's cards it would show on, and changes nothing until OK. A row with
a show condition has a mark whose tooltip reads it ("Shows only when Type is Spell") and opens it. Deleting a field or
a choice a show condition uses repairs it as rules are repaired (ADR 0025).

**Folders.** A folder is a group with `IsFolder` set (`GroupLayer.Folder`). It draws as a group does, so hiding or
locking it hides or locks what is in it, and a show condition on it shows or hides all of it. Unlike a group, a
folder only organises the panel: a click or a drag on the canvas, and Select all, pick the layers inside it
(`LayerGeometry.Pickable`); nothing in a hidden or locked folder can be picked. A folder never clips.

**The layers panel.** Groups and folders open and close (only the panel changes, so this isn't undoable). Layers
in a hidden or locked folder show faintly. Each row has a delete button beside its eye and lock. A double-click or
F2 renames in the row (Enter keeps, Esc puts back). Ctrl+J duplicates, as Photoshop's Layer via Copy: each copy sits
above its original with new IDs throughout and takes its bindings, show condition and variant rule changes, so it
looks the same on every card. Rows drag to reorder, above or below a row, or into a group or folder
(`LayerPanelEdits.Move`): dragged layers keep their order among themselves and their places on the card (moving
into or out of a moved group recomputes their transforms); a drop that would put a group inside itself or anything
beneath a clipping mask is refused with a message. The header's folder button, and *Put in a new folder* in the
menu, put the selected layers in a new folder, or add an empty one. The menu also has Group, Ungroup, Bring to front
and Send to back.

**Project format 7.** A group writes `"folder": true` when it is a folder. A template writes `showWhen`, a list of
`{ "layer", "when" }` after `bindings`, and `bindings` no longer has `visible`. Format 6 projects upgrade on opening:
each `visible` binding becomes a show condition (a yes/no field: *is yes*; any other: *is not empty*, which is what
the binding did) and the layer is made visible, since a hidden layer would never show.

## Consequences
- The designer reads as a design tool: colours from fields are chosen where colours are chosen, data is dragged onto
  what it changes, and "Show only when Rarity is Rare" says what it does.
- Show only when can test anything a rule can (is, is one of, contains, more than…), not only "has a value".
- Older Hammock versions can't open format 7 projects; this version opens every older format.
- Choices made here that the lead may revisit: Ctrl+J for duplicate (Illustrator has no single key for it), a delete
  button on every row (not only on hover), and canvas clicks picking the layer inside a folder.
