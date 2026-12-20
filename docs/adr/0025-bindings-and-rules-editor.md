# 0025. Bindings: layer properties from card fields (project format 6); the variant rules editor; field uses

- **Status:** Accepted; "Show when" and the From card data panel superseded by [ADR 0027](0027-designer-ui-point-release.md)
- **Date:** 2026-12-20

## Context
Step 8 of Phase 2 lets the lead connect a template to the card data beyond text: "bind the layers to fields: the
name, cost and type text, the art, a colour or a layer's visibility", and edit variant rules while seeing which
cards each one matches. Text was already bound (`FieldText`, ADR 0017) and art is linked per card (ADR 0023). ADR
0017 left two promises for this step: binding other properties, and, when a field or a choice that templates use is
deleted, telling the person what refers to it and offering to remove it, instead of refusing the edit.

## Decision
**A binding connects one property of one layer to one field.** `Template.Bindings` lists them
(`Binding(Layer, Property, Field)`), at most one per layer and property. The properties are a fixed set, for the
same reason rule changes are (ADR 0017): each is checked against its layer and field, and the format says exactly
what it is.

| Property | Layers | Fields | What a card's value does |
|---|---|---|---|
| Show when (`visible`) | any | any | shows the layer when the field has a value (yes/no: when yes), hides it otherwise |
| Opacity | any | number | the number in %, kept between 0 and 100 |
| Fill | shapes | text, choice | a solid fill of the colour it names |
| Outline colour (`strokeColour`) | shapes | text, choice | the outline's colour, if the shape has an outline |
| Text colour | text frames | text, choice | the text's colour |

A field **names a colour** as the designer types one (`ColourNames`, moved from the Services layer to the model so
evaluation can use it): a swatch's name, ignoring capitals ("Fire" → the Fire swatch, so the colour stays global and
CMYK), `#RRGGBB`, or four CMYK inks. A choice field whose choices are named like swatches is the natural way to
colour a frame by faction or type. Where a value can't be used (an empty field, a word naming no colour, a
placeholder for a number), the layer keeps the template's own value; the panel says so for the preview card, so a
typo in the data is visible, never silently ignored.

**Order.** `CardEvaluator.Adapt` applies bindings first and variant rules after them, so a rule ("Type is Legend →
gold frame") wins over a binding of the same property, as a rule is an exception to the general case.

**Format 6.** Template files gain `"bindings": [{"layer", "property", "field"}]` after `"layers"`, left out when
empty, so templates without bindings read exactly as before. The migration from format 5 changes nothing but the
format number. Removing a layer removes its bindings.

**Editing.** The Design mode's **From card data** panel lists the selected layer's bindable properties, each with
only the fields that can give it a value, and a note on what the preview card gives it. The **Variant rules** window
(opened from the canvas header) lists a template's rules in order, each with how many of its cards it matches; the
selected rule's conditions and changes are edited in place, and its matching cards are listed and can be shown on
the canvas. "Its cards" are those drawn with the template, or the open set's when no set uses it yet. Each change is
one undo step and applies at once. A condition is never half-made: a new one starts at "is not empty"; a test that
needs a value the editor can't choose (words, a number) waits for one before it applies; a value that doesn't fit
the field is explained and not used.

**Field uses.** `FieldUses.Broken(project, schema)` lists what a schema change would leave pointing at nothing:
text showing a deleted field, bindings whose field is gone or no longer of a type that fits, and variant and template
rules comparing with a deleted field or choice, or with values the new type can't hold. Deleting a field or a
choice, or changing a field's type, lists these in its confirmation, and `Transaction.FitTemplatesToSchema` removes
them in the same edit, so one undo restores everything. A rule loses the whole rule, not just the condition: without
it, the rule would match cards it never meant to. The exception is "is one of", which only loses the values that no
longer exist when others are left.

## Consequences
- The plan's "any property can be bound" is met by the properties a card frame needs now; others (an image chosen by
  a field, a position, a size) are new `BoundProperty` values, each a format change with a migration.
- Bindings compare by content with the template, so undo and "nothing changed" work as for layers.
- Choosing which template a card uses (`TemplateRule`) has no editor yet: sets use one template until a card type
  needs another, which the exit demo (step 10) will show.
