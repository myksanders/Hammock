# Cards that follow their data

[← Hammock guide](README.md)

One template draws many cards. To make them look different by their data (a red frame for fire
cards, a gem only on rare ones) you have four tools, from simplest to most specific. For a whole different layout, give a kind of card
[its own template](templates-for-cards.md).

1. **Fields in text frames**: `{Name}`, `{Cost}` (see [Designing templates](designing-templates.md#text-frames)).
2. **Colour or opacity from a field**: a layer's fill, outline, text colour or opacity taken from a field.
3. **Show only when**: a layer, folder or group that appears only on some cards ("Show only when Rare is yes").
4. **Variant rules**: "when a card matches this, change these layers".

Where a field and a rule change the same thing, **the rule wins**: rules are the exceptions to the general
case.

## The Card data panel

The **Card data** panel (left, under Layers) lists your fields with the values of the card you're previewing.
**Drag a field onto a layer**, on the card or in the Layers panel, and a menu shows what it can do there:

![What the Type field can do for the Border layer](images/card-data-drop.png)

| On | The field can |
|---|---|
| a text frame | **Show its words here** (replacing the frame's words) or **Add them to the words** |
| a shape | give its **Fill colour** or **Outline colour** (Text and Choice fields) |
| a text frame | give its **Text colour** (Text and Choice fields) |
| any layer | give its **Opacity** (Number fields, in %) |
| any layer | **Show only when** the field has a value, or **is** one of its choices (yes/no: is yes or no) |

Drop a field on an **empty part of the card** and Hammock makes a new text frame showing it. **Click** a field
to add it to the selected text frame's words. In the Text panel, the **field button** (the cylinder icon, beside
+) puts a field wherever the cursor is in the words.

Under a property that comes from a field, the panels say so: "**From Type**", with a button to stop using the
field and go back to the layer's own setting.

## Colour by field

A colour chip's picker has a second page, **Colour by field** (see
[the colour picker](designing-templates.md#the-colour-picker)). Choose a field and each card takes its colour
from its own value. The page lists every value the template's cards have, with the colour it gives and how many
cards have it; a value that isn't a colour is marked. OK applies it; the colour on the **Colour** page stays the
layer's own, for cards whose value isn't a colour.

![Colour by field](images/colour-by-field.png)

A field "names a colour" when its value is:

- a **swatch's name** (capitals don't matter): `Fire` uses the Fire swatch;
- `#RRGGBB`, such as `#E04A2F`;
- four **CMYK** ink percentages, such as `0 80 90 0`.

The neat way: make a Choice field (say **Element**: Fire, Water, Earth), make swatches with exactly those
names, and colour the frame by Element. Every card takes its frame colour from its element, and changing the
Fire swatch recolours every fire card at once.

### When a value can't be used

If the field is empty, or says something that isn't a colour (a typo such as "Fier") or a number, that card
keeps the layer's own setting. The note under the property tells you, for the card you're previewing, exactly
why, so mistakes in the data are visible rather than silently ignored. Use **Preview with** above the canvas to
check other cards.

## Show only when

Right-click a layer, folder or group in the Layers panel and choose **Show only when…**. Add conditions the same
way as in variant rules (below); the layer shows only on cards that meet all of them, and the window says how
many of the template's cards that is. **Show on every card** takes the conditions away.

![Show only when](images/show-only-when.png)

A layer with conditions has a mark on its row (an eye with a tick): point at it to read them, click it to change
them. The eye button still hides the layer on every card, and variant rules still apply on top. A condition on a
folder shows or hides everything in it.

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
keep, Hammock lists what uses it first: text in a frame, a colour or opacity from it, a Show only when, a rule. Confirming removes those uses in
the same step, and one Undo brings everything back.

A rule or a Show only when that compares with a deleted field or choice is removed **whole**, because without
that condition it would match cards it was never meant for. The exception is "is one of": it just forgets the value that no
longer exists and keeps the others.
