# A template for each kind of card

> Status: **built as proposed**, 2026-12-25, for 0.19 (ADR 0054), with the changes listed at the end. Asked for after comparing Hammock with cards from other games: sagas, split cards,
> double-faced cards. It also comes before the starting layouts of the [first run](first-run.md).

## The aim
One set, several frames: units on the unit frame, spells on the spell frame, sagas on their own. Hammock picks the frame from the
card's data, so changing a card's Type changes its frame everywhere: gallery, Design, export and print.

## What is there already
- A set can hold rules such as *Type is Spell → Spell frame*, the first match winning, with one template for every other card.
  They are saved, checked, kept right when fields change, and shown in History. **The project format doesn't change.**
- Drawing, gallery, export, preflight and printing already ask each card which template it uses.
- Each template can have its own back, drawn from the same card's fields. That is what a double-faced card needs.
- Printing already starts a new sheet when the card size changes.

Missing: any way to set the rules, and a Design tab that knows a template is for some of the cards only.

## 1. Choosing the template
- **The Templates panel says what each template is for**, under its name: *Type is Spell · 24 cards*, *Every other card · 61*, or
  *Not used in this set*.
- **Used for…** replaces **Use for this set**. It opens one window for the whole set:
  - **Choose by** a field, normally Type. Below it, one row per choice: the choice, how many cards have it, and its template.
  - The last row is **Every other card**. A type added later uses it until it gets its own.
  - In a row's template list: **Same as every other card**, any template, or **New from a copy…**.
  - **Exceptions**, above the rows, take any conditions (*Type is Unit and Rarity is Legendary → Legendary frame*), in the same
    editor as **Show only when…**. They are tried from the top down, before the rows.
  - Cards are counted where they end up, so a row or exception that never gets a card shows 0.
- Nothing changes until OK; then it is one undo step.
- Deleting a template says how many cards will go back to the template for every other card.

## 2. Making the next template
- **Duplicate** a template: layers, looks, rules, bindings, guides and all. Its back stays shared until it gets its own.
- **New template…** asks: empty, or a copy of one you have.
- **Copy and paste layers** (Ctrl+C, Ctrl+V), within a template and from one to another, in the same place, with their looks,
  field links and conditions. Hammock doesn't have this today, and several templates make it necessary.

## 3. Design follows the card
- **Preview with** lists the template's own cards first, then the set's other cards under a divider, so a template can be tried
  before it is used.
- Selecting a card in Cards, the gallery or preflight opens its template in Design. Choosing a card in **Preview with** never
  changes the template.
- Edit card design, from a card's right-click menu in Cards and the gallery, goes there directly.
- **Show only when…** and the colour picker count and show only the cards the template is for.

## 4. Sideways cards
- **Card is sideways** on a template swaps its width and height, for landscape cards such as battles. The canvas,
  gallery, export and print follow. The layers stay where they are, to be arranged again. A front and its back turn together.
- Split cards don't need it: they are upright cards with turned layers.

## What this gives for the cards you showed me
| Card | How |
|---|---|
| Saga | Its own template, with a text frame for each chapter, each from its own field |
| Split card, two in one | Its own template, with a second name, cost and rules from their own fields |
| Double-faced | Its own template with its own back, whose layers read the second face's fields |
| Battle | Its own template, sideways |

## Order of work
1. The rules and the window (1), then **Duplicate** and **New template…**.
2. Design follows the card (3).
3. Copy and paste of layers.
4. Sideways cards.
5. The guide: a page for this, and a worked saga. Pictures of the window for the lead to look at before merging.

Tests cover each part, including a set with three templates and a sideways one, exported and printed. Speed is checked on 1,000 cards.

## Left out for now
- **Linked parts**: one frame or cost badge shared by several templates, where changing it changes them all. A copy is separate
  from the moment it is made. This is the next thing worth building if keeping five frames in step becomes a chore.
- A template chosen by hand for a single card, against its data. An exception on its name does it.
- Splitting one text field into chapters by itself.

## For the lead to decide
- **A. Parts shared by templates.** Copies now, linked parts later. *Proposed*, because the real set will show which parts need it.
- **B. Selecting a card opens its template in Design.** *Proposed: yes.* The other way keeps the open template until you change it.
- **C. Sideways cards in this release.** *Proposed: yes, last*, so it can slip without holding up the rest.

**Decided 2026-12-25:** A, B and C as proposed.

## What changed in the building
- **Sideways cards are turned on the sheet**, where the plan had them start a new one. They share sheets and cuts with the upright cards.
- **Front and back turn separately**, not together, so a landscape card can keep the upright back of the whole deck.
- **Cut** (Ctrl+X) came with copy and paste. The right-click item is called **Open in Design**.
- **Preview with** says beside each other card which template it uses, in place of a divider.
- The exceptions sit under the rows in the window, since most sets start with the rows. A line says that they come first.
- The guide's page explains the saga step by step.
