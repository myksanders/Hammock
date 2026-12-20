# 0017. Template model: a tree of layers, field text, variant rules; project format 2

- **Status:** Accepted
- **Date:** 2026-12-20

## Context
Phase 2 lets the lead design a card frame in Hammock and see every card drawn with it (decision F of
`docs/plans/phase-2.md`). That needs a model of a card layout that:
- covers what a frame is made of: shapes, gradients, pictures, the card's own art, text from the card's fields;
- adapts to each card ("spells get a blue background", "hide the cost gem when there is no cost");
- lets one set use several layouts (units and spells look different);
- is edited through transactions and undone like everything else (ADR 0008);
- is stored as readable, stable JSON that diffs well in snapshots (ADR 0012, 0015);
- can be checked: a broken template must be refused, never half-drawn.

## Decision
**A template is a tree of layers.** `Template` holds a card size, bleed and safe margin (3 mm each by
default, shown as guides), its layers in drawing order (first at the bottom) and its variant rules.
Templates live in `Project.Templates`, keyed by `TemplateId`. A layer has an ID (unique in its template), a
name, a transform (position, rotation, scale), opacity, visibility and a lock. The kinds:
- **group**, which may **clip** its other children to its first child, a shape. Clipping is a flag on the
  group, not a separate kind, so turning it on or off doesn't rebuild the tree;
- **rectangle** (with corner radius), **ellipse** and **path** (lines and cubic curves): shapes with an
  optional fill and stroke;
- **image**: a picture that belongs to the project (`assets/…`, ADR 0019 will cover the library);
- **art frame**: the box the card's own linked art appears in (decision E). Fill, fit or placed by hand;
- **text**: a box of plain text (decision G) mixing fixed words and field values, with one style.

All lengths are EMUs (ADR 0011). Collections in the model are `ValueList<T>`: immutable, compared by
content, so two templates with the same layers are equal and undo can tell when nothing changed.

**Paint.** A fill or stroke is a solid colour, a linear gradient or a radial gradient. Gradients come now,
not later, because the frame is designed in Hammock. A colour is RGB (sRGB or Adobe RGB) or CMYK inks
(0–100). How CMYK is shown on screen and converted waits for Phase 4's colour management; the model keeps
what the designer chose.

**Binding fields.** Text content is a list of parts, each literal text or a field (`FieldText`). The art
frame is bound by the card's art link, not by a property. General "property = field" bindings (a colour
taken from a field, say) aren't needed for the frame the lead has in mind; variant rules cover the same
need in a way that can be checked. They can be added as new layer properties later.

**Variant rules** adapt a template to a card: `when <condition> → changes`. A condition is a list of
clauses that must all hold; a clause tests one field: is, is not, is one of, contains, is empty, is not
empty, and number comparisons. Text compares ignoring capitals; placeholders such as "(x)" never satisfy a
number comparison. Changes are a fixed set of typed overrides: show or hide a layer, set a shape's fill or
stroke paint, set a text colour, set opacity. Rules apply in order, so when two change the same thing the
later one wins, as with layers stacking. A fixed set, instead of "any property by name", means every change
is checked against the layer it targets, and the format says exactly what each one is. New kinds are added
as the frame needs them.

**Choosing a template.** A set has a default template and ordered **template rules**
(`when <condition> → template`). The first rule that matches picks the template, like "if … else if …";
otherwise the default applies. Putting this on the set, not in each template, keeps the choice in one place.

**Validity.** `TemplateValidator` (part of `ProjectValidator`) refuses: duplicate or blank names; negative
bleed; duplicate layer IDs; opacity outside 0–1; zero scale; non-positive sizes; bad strokes and dashes;
gradients with fewer than two stops, stops out of order or out of range, or no extent; CMYK out of range;
a clipping group that doesn't start with a shape; asset paths that leave the project; text that names a
missing field or has an unusable style; rule changes aimed at missing layers or the wrong kind of layer;
clauses whose tests or values don't fit their field; sets that use missing templates.

**References are refused, then followed.** Removing a layer also removes the rule changes aimed at it (the
rule keeps its condition). Renaming or merging a choice renames it inside every rule. Deleting a field or
a choice, or changing a field's type, while a rule or text refers to it is refused by the validator. The
editing step (plan step 8) will tell the person what refers to it and offer to remove those references.

**Format 2.** Each template is a file `templates/<id>.json`, written with the same stable rules as cards.
Sets in `project.json` gain `"template"` and `"templateRules"`, left out when empty. Paths are stored as
compact text in millimetres (`"M0 0 L10 0 C12.5 0 14 2.25 14 4 Z"`); colours as `{"rgb": "#C0392B"}` or
`{"cmyk": [0, 70, 80, 10]}`. Opening a format-1 project upgrades it in memory (it has no templates, so the
migration only raises the version); the first save backs up the old files and writes format 2.
`ProjectFormat.ItemFolders` lists the folders that hold one file per item (`cards`, `templates`), so
backups, recovery and full rewrites can't forget one. Snapshots report template changes in their history
and suggested messages.

## Consequences
- The renderer (step 2, ADR 0018) gets a closed set of layer kinds and changes to draw, and can be tested
  with golden images.
- Every new layer kind, paint or rule change is a format change: a new format number and a migration
  (ADR 0012). That is deliberate: an older Hammock refuses a newer project instead of dropping what it
  doesn't know.
- Templates are compared by content, which costs a walk of the tree. Templates are small (tens of layers),
  so this is cheap; cards, of which there are thousands, are unaffected.
- A layer's ID is stable for its life, so rules and future per-card overrides can point at it safely.
