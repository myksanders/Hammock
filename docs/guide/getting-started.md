# Getting started

[← Hammock guide](README.md)

This page takes you from nothing to a set of cards of your own. It takes a few minutes, and you can't break anything on the
way: nothing is saved until the end, and afterwards **Ctrl+Z** undoes every step.

Choose **New project…** on the start screen, or **File → New Project…**. The window asks one thing at a time, with a card
drawn beside every page.

![The New project window](images/new-project.png)

- You **have a spreadsheet** of your cards: [bring it in](#from-a-spreadsheet).
- You're **starting fresh**: [say what your cards have](#from-an-idea).
- You'd rather **look around first**: [take the example](#from-the-example).

**Start with an empty project** skips all this and gives you a project with nothing in it.

## From a spreadsheet

In Google Sheets, choose **File → Download → Comma-separated values (.csv)**. In Excel, save a copy as **CSV UTF-8**. The first
row should hold the column names, and each row after it is one card.

1. Choose **A spreadsheet of cards** and pick the file.
2. Check which column holds **the card's name**.
3. Look down the kinds. Hammock guessed them from what is in each column. A column such as Type or Rarity works best as a
   **Choice**, and long rules text as **Multi-line text**. Set columns you don't need to **Leave out**.

Turn the pages under the card to see your other cards. When it looks right, press **Next** and
[pick a look](#pick-a-look).

When the sheet changes later, import it into the project and match the cards by name, so they are updated rather than added
twice: see [Importing and exporting CSV](projects-and-cards.md#importing-and-exporting-csv).

## From an idea

1. Choose **Just an idea** and tick what your cards have: a cost, a type, rules, and so on. For **Type** and **Faction**, type
   your own kinds with commas between them.
2. Type your first card or two. Make them different: one with a long name, one with a lot of rules. They show you early
   whether a design has room.
3. Press **Next** and [pick a look](#pick-a-look).

You can add, rename and remove fields at any time in **Project → Fields…**, so don't try to get them all right now.

## From the example

**Show me an example** gives you a copy of a small finished game: ten cards with their art, on five different frames. Click
its layers in Design, change its colours, print it. It's yours to take apart.

## Pick a look

![Picking a layout, with a card from the spreadsheet](images/new-project-look.png)

Choose the [card size](card-sizes.md), or type your own, and one of the [starting layouts](starting-layouts.md), drawn with your own cards. Under **Fill it with**
is each part of the layout and the field that fills it; change any that Hammock got wrong. **Realm** is what colours the frame:
each choice of the field you give it gets a colour of its own.

The pictures are only samples. **An empty card** gives you nothing to begin from, for [drawing your own](#draw-your-own-design).

## Name it

Give the project a name. Hammock makes a folder for it in **Documents**, inside **Hammock**; press **Choose another place…** to
keep it somewhere else. The folder is the project, and Hammock saves into it by itself as you work.

Press **Create project** and your cards open in **Design**, with three things to try along the top:

- **Change the colours** selects the frame. Its colour comes from the **Swatches** panel: change a swatch there and every
  card with it follows.
- **Add your art…** links [each card's picture](pictures-and-card-art.md#card-art).
- **Print a page…** puts the cards on paper, [ready to cut out](printing.md).

Go to **Cards** to see the whole set in the **Set gallery** and to change the cards' words. A red ⚠ marks cards whose words
don't fit.

## Draw your own design

1. Go to the **Design** tab and press **+** in the **Templates** panel. Leave **An empty card** chosen and name the template.
2. Press **M** and drag a rectangle over the whole card, out to the outer edge (the **bleed**, which is trimmed off). Give it
   a colour under **Fill and outline**. That's the frame.
3. In the **Card data** panel, drag **Name** onto an empty part of the card. Hammock makes a text frame that shows each
   card's own name. Do the same with **Cost** and **Rules**, then move and size the frames, and choose their font and size in
   the **Text** panel.
4. Change the card in **Preview with**, above the canvas, to see the design with each card's words.

To give each type its own colour, make a swatch named exactly like each choice, such as **Fire** and **Water**. Then drag
**Type** from **Card data** onto the frame and choose **Fill colour**. For more, such as a gem only on rare cards, see
[Cards that follow their data](card-data-and-rules.md).

When one kind of card needs a frame of its own, give it [its own template](templates-for-cards.md).

## Where to go next

- Add a shadow, a bevel or an outline: [Ready-made effects](looks-and-nodes.md#ready-made-effects).
- Put icons in rules text and explain keywords automatically:
  [Symbols](designing-templates.md#symbols-small-pictures-in-the-text) and
  [Keywords](designing-templates.md#keywords-and-reminder-text).
- Print a set to play with this evening: [Printing](printing.md).
- Before a big change, choose **Project → Take snapshot…**, so you can always
  [come back to this point](projects-and-cards.md#snapshots).

Stuck on something? Rest the pointer on it and press **F1**.
