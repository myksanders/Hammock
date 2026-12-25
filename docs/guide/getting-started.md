# Getting started

[← Hammock guide](README.md)

This page takes you from nothing to a set of cards. First you make a project, then you give it cards in one of two ways:

- You **have a spreadsheet** of your cards: [bring it in](#from-a-spreadsheet).
- You're **starting fresh**: [set up the cards by hand](#from-scratch).

Both lead to the same place: [designing the card](#design-the-card). You can't break anything on the way. **Ctrl+Z** undoes
every step.

## Make a project

1. On the start screen, choose **New project…** (or **File → New Project…**).
2. Pick an **empty folder** for the game. The folder is the project, and Hammock saves into it by itself.
3. Give the project a name.

You land on the **Cards** tab with one empty set, **Core set**, of poker-size cards (63 × 88 mm). Right-click the set to
rename it or change its card size.

## From a spreadsheet

In Google Sheets, choose **File → Download → Comma-separated values (.csv)**. In Excel, save a copy as **CSV UTF-8**. The first
row should hold the column names, and each row after it is one card.

1. Choose **Import CSV…** and pick the file. Nothing changes yet: you see a preview first.
2. Each column shows what it **becomes**. In a new project every column becomes a **new field**, with a kind guessed from its
   values. Check the guesses: a column such as Type or Rarity works best as a **Choice**, and rules text as **Multi-line
   text**. Set columns you don't need to **Don't import**.
3. Look down the rows. Untick any that aren't cards, such as notes or totals.
4. Press **Import**. If something looks wrong, press **Ctrl+Z** and import again.

Your cards are in the grid. When the sheet changes later, import it again and match the cards by name, so they are updated
rather than added twice: see [Importing and exporting CSV](projects-and-cards.md#importing-and-exporting-csv).

## From scratch

1. Choose **Add fields…** in the empty grid (or **Project → Fields…**). Fields are what every card has. For most games these
   are a good start:

   | Field | Kind |
   |---|---|
   | Name | Text |
   | Cost | Number |
   | Type | Choice, with a choice for each type of card |
   | Rules | Multi-line text |

2. Close the window and press **Add card**. Fill it in, in the grid or in the **Card** panel on the right.
3. Add two or three more, and make them different: one with a long name, one with a lot of rules text. They show you early
   whether a design has room.

You can add, rename and remove fields at any time, so don't try to get them all right now.

## Design the card

**The quick way** is to begin from a finished design. Go to the **Design** tab, press **+** in the **Templates** panel, pick one of
the [starting layouts](starting-layouts.md) and press **Create**. Your cards are drawn with it straight away, and you can change
every part of it.

**To draw your own:**

1. Go to the **Design** tab and press **+** in the **Templates** panel. Leave **An empty card** chosen and name the template. The
   set starts using it straight away.
2. Press **M** and drag a rectangle over the whole card, out to the outer edge (the **bleed**, which is trimmed off). Give it
   a colour under **Fill and outline**. That's the frame.
3. In the **Card data** panel, drag **Name** onto an empty part of the card. Hammock makes a text frame that shows each
   card's own name. Do the same with **Cost** and **Rules**, then move and size the frames, and choose their font and size in
   the **Text** panel.
4. Change the card in **Preview with**, above the canvas, to see the design with each card's words.

Go back to **Cards** and look at the **Set gallery**: every card is drawn. A red ⚠ marks cards whose words don't fit.

## Make cards differ

Say Type has the choices Fire and Water, and each should have its own frame colour:

1. Select the frame, give it the fire colour and press **+** in **Swatches**. Name the swatch **Fire**, exactly as the choice.
   Do the same for **Water**.
2. Drag **Type** from **Card data** onto the frame and choose **Fill colour**.

Every card now takes its frame from its type, and changing a swatch recolours all of its cards at once. For more, such as a
gem only on rare cards, see [Cards that follow their data](card-data-and-rules.md).

When one kind of card needs a frame of its own, give it [its own template](templates-for-cards.md).

## Where to go next

- Give each card its illustration: [Card art](pictures-and-card-art.md#card-art).
- Add a shadow, a bevel or an outline: [Ready-made effects](looks-and-nodes.md#ready-made-effects).
- Put icons in rules text and explain keywords automatically:
  [Symbols](designing-templates.md#symbols-small-pictures-in-the-text) and
  [Keywords](designing-templates.md#keywords-and-reminder-text).
- Print a set to play with this evening: [Printing](printing.md).
- Before a big change, choose **Project → Take snapshot…**, so you can always
  [come back to this point](projects-and-cards.md#snapshots).

Stuck on something? Rest the pointer on it and press **F1**.
