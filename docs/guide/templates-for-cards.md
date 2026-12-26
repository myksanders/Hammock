# A template for each kind of card

[← Hammock guide](README.md)

One set can use several templates: units on the unit frame, spells on the spell frame, sagas on their own. Hammock picks each
card's template from its data, so when a card's Type changes, its frame changes everywhere: the gallery, Design, export and
print.

![A set with five templates in the gallery](images/gallery-mixed.png)

## Choosing which cards use a template

Under the **Templates** list on the Design tab, press **Used for…**. The window covers the whole set.

![The Templates window](images/templates-for-cards.png)

- **Choose by** a field with choices, normally Type. Each choice gets a row with the number of cards that have it.
- In a row, choose a template, or **New copy of…** to make one from the template every other card uses. The new template is
  named after the row, and made when you press OK.
- **Same as every other card** leaves the choice to the last row. So does a type you add to the field later, until you give it
  its own template.
- **Every other card** is the template for all the cards that no other line decides.

Nothing changes until **OK**, and one Undo takes it all back.

### Exceptions

An exception comes before the rows: *Rarity is Legendary* uses the legendary frame, whatever the card's Type. Press **Add an
exception**, set its conditions as in [Show only when](card-data-and-rules.md#show-only-when), and choose its
template. All its conditions must be true. With several exceptions, the top one wins; the arrow moves one up.

To give a single card its own template, make an exception on its name.

### What the Templates panel says

Under each template's name is what it is for: *24 cards · Type is Spell*, *61 cards · Every other card*, or *Not used in this
set*.

## Making the next template from one you have

- **New template** (**+**) asks what to start from: a [starting layout](starting-layouts.md), an empty card, or a copy of any template.
- **Duplicate** copies the selected template: layers, looks, rules, fields and guides. The copy shares the original's back until
  you give it its own.
- **Copy layers from one template to another** with Ctrl+C and Ctrl+V. They land in the same place on the card, with their looks,
  their fields and their Show only when conditions. Ctrl+X cuts.

A copy is separate from the moment you make it: changing the unit frame's border later doesn't change the spell frame's.

## Going from a card to its template

- **Select a card** in Cards or the gallery and Design shows it on its own template. **Open in Design**, when you right-click the
  card, goes straight there.
- **Preview with**, above the canvas, does the same: choose a card there and its template opens.
- **To try a card on another template**, press the lock beside Preview with. The open template then stays while you choose cards, and the list
  says which template each one really uses. The cards aren't changed. A template that no card uses yet stays open without the lock.

## Sideways cards

Press **Sideways** under the templates list to turn the side you see to landscape, or back to upright. The layers stay where they
are, for you to arrange again. Front and back turn separately, so a landscape card can keep the upright back the rest of the deck has.

The gallery and exported pictures show the card sideways. On paper, sideways cards are
[turned to fit among the upright ones](printing.md#sideways-cards).

## A saga, step by step

A saga has chapters instead of one rules box, so it needs fields for them and its own frame. The quick way is the
[**Saga** starting layout](starting-layouts.md), which can add the three fields for you. To make one from your own frame:

1. In **Project → Edit Fields…**, add **Saga** to the choices of Type, and three fields of several lines: *Chapter I*,
   *Chapter II* and *Chapter III*. Fill them in for your saga.
2. On the Design tab, press **Used for…**. In the **Saga** row choose **New copy of…** your usual frame, and press OK. A template
   called Saga joins the list.
3. Select the saga in Cards and go to Design. It opens on the new template.
4. Delete the rules text and its panel. Move the art to the right half of the card.
5. Draw a panel on the left with a text frame on it, and drag **Chapter I** from the Card data panel onto the text frame, choosing
   **Show its words here**. Select both layers, press Ctrl+D twice, and drag the copies down. Drop *Chapter II* and *Chapter III* on
   their text frames.

![A saga frame, with a text frame for each chapter](images/saga-frame.png)

Other layouts work the same way:

| Card | How |
|---|---|
| Two cards in one | A second name, cost and rules, each from its own field, on the lower half. For halves that read sideways, turn the layers. |
| Double-faced | Its own template with its own [back](designing-templates.md#card-backs), whose layers show the second face's fields |
| Landscape | Its own template, turned **Sideways** |
