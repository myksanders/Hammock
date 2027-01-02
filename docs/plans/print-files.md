# Ready to print, foil included

> Status: **agreed** for 0.24 by the lead on 2027-01-02, card sizes first. Step 1 is built (ADR 0065). It builds part 4 of [finishes](finishes.md), which waited for a printer's rules, and takes in what the [print test](print-test.md) finds.

## Goal
Hammock's cards have foil and gloss, but no printer can use them yet: the PDF holds the ink alone. After this, a deck leaves Hammock as the files a card printer asks for.

**Exit:** the lead orders a small run of foil cards, from files that Hammock made and nobody touched in another program.

![Two cards, and the white ink, foil and preflight of each](print-files.png)

*Made from two of Hammock's recipe cards with the finishes it has today. The window would print well. In the snow globe, about a third of the foil is finer than 0.3 mm.*

## What printers ask for
Read on 2026-12-27 and 28. Rules change, so check with the printer before an order.

| Printer | Finishes | Finest foil | Cards and backs |
|---|---|---|---|
| [C2S](https://c2s.co.th/en/tcg-file-guide/) | A black-and-white picture each: `01_WHITE`, `01_UV`, `01_FOIL` beside `01_ART` | 0.3 mm | A picture a card, one shared back |
| [Trading Card Memories](https://www.tradingcardmemories.com/design-tools) | A page after the side it belongs to | not said | One PDF: front A, back A, front B, back B |
| [Panda](https://pandagm.com/wp-content/uploads/2022/10/PandaGM-GraphicDesignGuidebook-V4-0922.pdf) | A separate file or layer, in one ink | not said | One PDF: all fronts, then the shared back. Different backs go in a second file |
| [Print Promotion](https://printpromotion.com.au/custom-holo-foil-trading-cards.php) | A page each, in a named spot colour, as vectors | 0.2 mm | One PDF for each design |

They agree on what matters: a separate picture for each finish, the size of the card with its bleed, black where the finish goes.

There are **two ways to make foil**, and they need opposite files:
- **Foil stock:** the whole sheet is foil. White ink goes under everything that shouldn't shine.
- **Stamped foil:** foil is pressed on where you want it, on top of the ink.

## What changes

### 0. Card sizes that work
Hammock knows seven card sizes and any custom one, but you'd hardly know it. After New Project, the size is only in a right-click menu on the set. Choosing another one there changes the set's label and nothing
else: the templates, the cards and the PDF all stay as they were, without a word.
- **Changing the size changes the cards.** The set's templates are fitted to the new size as starting layouts already are: scaled evenly, with backgrounds and full-bleed art stretched to the new edges. Or the
  layers stay the size they are, in the middle, for a small change such as poker to US poker. One undo takes it all back.
- **The size is in sight** at the top of Design, and a click changes it.
- **New Project** offers a custom size too, and more ready-made ones: Euro (59 × 91 mm), square (70 × 70 mm), mini square (51 × 51 mm) and jumbo (5 × 7 in).
- **More than one size in a game.** Sets can each have their own today. A template gets its own size as well, so a set can hold large boss cards beside ordinary ones. Print Setup already starts a new sheet for another size.

### 1. Finishes in Print Setup
A **Finishes** part, shown when the cards have any:
- **Foil is made with:** foil stock and white ink, or stamped foil.
- **Send them as:** extra pages in the PDF, or black-and-white pictures beside the cards, with names you can change.
- The preview steps through ink, white ink, foil and gloss.

### 2. Preflight for finishes
- Foil, gloss or a gap in them finer than the printer allows (0.3 mm unless changed), shown in red on the card.
- Soft edges, which become hard ones. A finish is there or it isn't.
- Gloss over foil, which C2S refuses.
- A reminder that foil can land 1 to 2 mm off, when it follows a thin outline.

### 3. Fronts first, then backs
A new choice under **Backs**: every front, then every back in the same order, or once when all cards share it. Also as two files.

### 4. Smaller PDFs
A test deck of 1,000 cards made a PDF of 467 MB. Two causes: a picture used on several cards is stored again for each, and pictures are never compressed as photographs are.
- Each picture is stored once.
- Pictures are compressed at high quality, with **Exact** in Print Setup for no loss at all. Pixel art and the finishes always stay exact.
- On our example art, this made pictures in CMYK about half the size, before counting repeats.

### 5. Tabletop Simulator
**File > Export for Tabletop Simulator…** writes sheets of up to 69 cards with their backs, and a deck file with each card's name, so searching the deck in the game works. Copies come from the same number field as
in Print Setup.

### 6. What the print test shows
Known so far: crop marks on Letter end 1.7 mm from the paper's edge, where many printers can't reach, and preflight says nothing about small text. Trading Card Memories asks for 6 pt or more. The lead's result sheet decides our number.

## Decisions
- **A. Two ways to send finishes, and no list of printers.** *Proposed:* pages in the PDF, or pictures. Between them they fit three of the four printers above. Built-in settings named after printers would go wrong quietly
  when a printer changes its rules.
- **B. Finishes are solid.** *Proposed:* half or more counts as foil, less as none. Soft foil stays as it is on screen and in 3D, with preflight saying what the printer will get.
- **C. Pictures are compressed unless you say otherwise.** *Proposed:* yes, at a quality where the difference can't be seen in print. The lead judges two prints side by side first.
- **D. Tabletop Simulator gets a deck file, not just pictures.** *Proposed:* yes, if someone with the game can try it. Without that, only the sheets.

- **E. A size belongs to the set, and a template may differ.** *Proposed:* yes. Most games need one size, and a few cards that stand out.

## Order of work
1. **Card sizes.** *Exit:* the example game becomes tarot size and back again in two clicks, and prints at both. An **ADR** if templates get their own size.
2. **Smaller PDFs.** Measure again with the 1,000 cards. *Exit:* the example deck looks the same at 400%.
3. **Fronts first, then backs**, and two files.
4. **Finishes:** white ink, foil and gloss as pages and as pictures. A new project format (21) with its migration, and an **ADR**. *Exit:* the pages line up with the ink to the pixel.
5. **Preflight for finishes**, and the preview.
6. **Tabletop Simulator.**
7. **The print test's fixes**, when the result sheet is in.
8. The test that failed once on a slow Mac (`LiveLooksTests`) stops depending on the clock. Guide, *What's new*, release.

Each step is useful alone, so 0.24 can go out after any of them from the fourth on.

## What to watch out for
- **Nobody has printed from these files yet.** Reading a printer's rules isn't the same as passing them. Send one design and ask for a proof before a full order.
- **Compression in CMYK** needs an encoder of our own or a new library with a permissive licence (ADR 0004). If neither is good enough, pictures are only stored once.
- **Holographic patterns** come from the printer's foil, so Hammock's sparkle or rays show the idea, not the result.

## Not in this batch
- **Finishes as vectors**, which Print Promotion insists on for stamped foil. Hammock's finishes can come from any look, so they are pictures. Tracing their edges is possible later.
- **Other shapes**, such as round and hexagonal cards. The vision keeps to rectangles until those are excellent.
- **Embossing and etched lines.** Both need a die or a second set of rules.
- **Google Sheets.** Other card tools read them directly. Worth its own plan.
- **Quicker edits in big sets.** With 1,000 cards, changing one name takes 0.1 to 0.4 seconds, as Hammock looks at every card again.

## After this
[Change it once](shared-parts.md) in 0.25: parts and looks shared between templates.
