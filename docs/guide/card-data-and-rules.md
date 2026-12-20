# Cards that follow their data

[← User guide](README.md)

One template draws every card of a set. To make cards look different by their data (a red frame for fire
cards, a gem only on rare ones) you have three tools, from simplest to most specific:

1. **Fields in text frames**: `{Name}`, `{Cost}` (see [Designing templates](designing-templates.md#text-frames)).
2. **From card data**: one layer property taken straight from one field.
3. **Variant rules**: "when a card matches this, change these layers".

Where a binding and a rule change the same thing, **the rule wins**: rules are the exceptions to the general
case.

## From card data

Select one layer in Design. The **From card data** panel (right side) lists what that layer can take from a
field. Each list offers only the fields that can give it a value.

![The From card data panel](images/from-card-data.png)

| Property | For | Field | On each card |
|---|---|---|---|
| **Show when** | any layer | any | The layer shows when the field has a value (a yes/no field: when it says yes), and hides otherwise. |
| **Opacity** | any layer | Number | The number is the opacity in % (0 to 100). |
| **Fill** | shapes | Text or Choice | The shape is filled with the colour the field names. |
| **Outline** | shapes | Text or Choice | The outline takes the colour the field names (if the shape has an outline). |
| **Text colour** | text frames | Text or Choice | The words take the colour the field names. |

Choose **Not bound** to go back to the layer's own setting.

### Colours from data

A field "names a colour" when its value is:

- a **swatch's name** (capitals don't matter): `Fire` uses the Fire swatch;
- `#RRGGBB`, such as `#E04A2F`;
- four **CMYK** ink percentages, such as `0 80 90 0`.

The neat way: make a Choice field (say **Element**: Fire, Water, Earth), make swatches with exactly those
names, and bind the frame's **Fill** to Element. Every card takes its frame colour from its element, and
changing the Fire swatch recolours every fire card at once.

### When a value can't be used

If the field is empty, or says something that isn't a colour (a typo such as "Fier") or a number, that card
keeps the layer's own setting. The panel tells you, for the card you're previewing, exactly why, so mistakes
in the data are visible rather than silently ignored. Use **Preview with** above the canvas to check other cards.

## Variant rules

Click **Variant rules…** above the canvas. Each rule reads like a sentence: **When** the card matches these
conditions, **Then** make these changes.

![The Variant rules window](images/variant-rules.png)

- **Add rule** adds one. Each rule in the list shows how many changes it makes and how many cards it matches
  ("3 of 6 cards").
- **Earlier** and **Later** reorder them. Rules apply top to bottom, so where two rules change the same thing,
  the later one wins.
- **Delete** removes the selected rule.

### Conditions (When)

**Add condition** picks a field and a test. With several conditions, a card must match all of them.

| Field kind | Tests |
|---|---|
| Text, Multi-line text | is, is not, is one of, contains, is empty, is not empty |
| Number | is, is not, is one of, is less than, is at most, is more than, is at least, is empty, is not empty |
| Choice | is, is not, is one of, is empty, is not empty |
| Several choices | contains, is empty, is not empty |
| Yes / no | is, is empty, is not empty |

For "is one of", type the values separated as the box hints (on a Choice field, pick them).

A new condition starts as "is not empty". A test that needs a value you type applies once you've typed it and
pressed Enter; a value that doesn't fit the field (a word for a number) is explained and not used. A rule with
no conditions applies to every card.

### Changes (Then)

**Add change** picks a layer (by its name in the Layers panel) and what to do to it:

- **Hide** or **Show**,
- **Opacity (%)**,
- **Fill colour** (or **No fill**), **Outline colour**, **Text colour**: typed as a swatch name, `#RRGGBB` or CMYK.

### Matching cards

Under the rule, **Matching cards** lists the cards it applies to. Click one to show it on the canvas.

Every edit in the window applies at once and is one undo step.

## When you change fields later

If you delete a field or a choice that templates use, or change a field's type in a way the templates can't
keep, Hammock lists what uses it first: text in a frame, a binding, a rule. Confirming removes those uses in
the same step, and one Undo brings everything back.

A rule that compares with a deleted field or choice is removed **whole**, because without that condition it
would match cards it was never meant for. The exception is "is one of": it just forgets the value that no
longer exists and keeps the others.
