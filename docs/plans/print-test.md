# Print test plan

> **Status:** in progress (2026-12-26). Step 1 is built: the deck and the result sheet are in [print-test](../../print-test/README.md). Round 1, printing at
> home, is next. This is the last step of [Phase 4](phase-4.md): "a full set
> printed by a real print shop, and as home print-and-play".

## Goal
Cards printed from Hammock are the right size, line up front to back, read well and have the colours Hammock showed. Where they
don't, we know by how much, and what to change.

Tests already compare the PDF with the screen, and split it into its inks. None of that involves paper: no ruler, cut, printer or press.

## Found before printing
| What | Why it matters | Proposal |
|---|---|---|
| **Crop marks run too close to the edge on US Letter.** Nine poker cards leave 7.7 mm above and below, and the marks end 1.7 mm from the paper's edge. | Many home printers can't print that far out, so the top and bottom marks may come out short or not at all. | Test it as it is, and also with shorter marks. Then change the starting setup to what prints. |
| **"Poker" is 63 × 88 mm; American printers cut 2.5 × 3.5 in** (63.5 × 88.9 mm). With bleed, our pictures come out at 815 × 1110 pixels, and MakePlayingCards asks for at least 822 × 1122. | The shop's site may refuse the picture or stretch it. | Add a **US poker** size (2.5 × 3.5 in, ⅛ in bleed), which gives 825 × 1125. |
| **Preflight says nothing about small text.** | The thing most likely to disappoint on a rules-heavy card. | Let the test say how small is too small, then warn below that. |
| **Preflight says nothing about too much ink** in typed CMYK colours. | Shops set a limit. Above it, ink smears or the file is refused. | Add a check, with the limit in the print setup. Before round 2. |

## The test deck
One sheet of nine cards, made as an ordinary Hammock project and drawn in Hammock. It is invented, so it can be shared and kept in the repository.
Each card answers one question, and says on its face what to look for.

| Card | Question |
|---|---|
| 1. Ruler | Is it actual size? Lines of exactly 50 mm across and 80 mm down. |
| 2. Target, front and back | How far did the cut stray, and how far apart are front and back? Rings every 0.5 mm. |
| 3. Small text, dark on light | What is the smallest size that reads well? 9 pt down to 4 pt, in a serif and a sans serif. |
| 4. Small text, light on dark | The same, where ink closes the letters up. |
| 5. Lines | Which is the thinnest outline that holds? 2 pt down to 0.1 pt, dark and light. |
| 6. Colours | Do the frame colours match the screen? The swatches of the starting layouts, and vivid ones that paper can't reach. |
| 7. Greys and blacks | Do dark tones stay apart? Is black text pure black? Do gradients show bands? |
| 8. Pictures | Is 300 ppi needed? One picture at 100, 150, 200, 300 and 600. |
| 9. Looks | Do glows, shadows, blend modes, outlines and symbols print as shown? |

A second sheet holds **nine of your own cards**: the longest rules text, the darkest art, one of each frame. You export that one on your own
computer, so your cards never leave it.

## Round 1: at home
1. Export both sheets with a home setup, on Letter or A4, with **backs on both sides, flipped on the long edge**.
2. Print at **actual size** (100%), first on plain paper, then on the heaviest card stock your printer takes.
3. Measure cards 1 and 2 before cutting. Type the front-to-back difference into **Nudge backs** and print again.
4. Cut one sheet with cards touching and one with gaps, to see which is easier.
5. Fill in the result sheet: a page printed with the deck, with a box for each question. A photo of the page is enough for me.

| It passes when | |
|---|---|
| Size | The 50 mm and 80 mm lines are within 0.5 mm |
| Crop marks | Every mark is on the paper and long enough to lay a ruler against |
| Front to back | Within 1 mm after the nudge |
| Your cards | You would play with them: every word reads at arm's length |

If a size is wrong in one direction only, or by the same share in both, it's most likely the printer's scaling. We'd print again before touching Hammock.

## Round 2: a print shop
This tests what a home printer can't: CMYK, the shop's profile, and a professional cut.

*Proposed:* **a local shop with a digital press**, asked for a single proof of the same two sheets. It takes a PDF, which is the part of Hammock
that has never been proven, and you can talk to the person who opens the file. Ask them:
1. Do you take PDF/X-4? If not, which kind?
2. Which colour profile should I use, and can you send me the file?
3. How much bleed, and do you want one card per page or whole sheets?
4. What is your limit for total ink?
5. Which card stock do you suggest, and can you cut and round the corners?
6. Can I have one proof before the full order?

Then add the profile in Print Setup, look at the cards with **Proof Colours**, and export. Judge the proof in daylight beside that proof view, not beside the
normal screen colours, which are always brighter.

**Online card printers are a separate route.** The Game Crafter takes PNG pictures, and MakePlayingCards takes pictures as well as PDF. They are good for a boxed
deck, and test Hammock's picture export and the US poker size, but The Game Crafter's route doesn't test the PDF. Worth doing after the proof.

## How the work is split
1. **Prepare** (Claude): the test deck, the result sheet, the US poker size, the ink check. Measure the PDF's lines and marks in a test, so that a wrong
   size on paper can only be the printer.
2. **Round 1** (the lead): print, measure, cut, send the result sheet.
3. **Fix** (Claude): the Letter marks, the small-text warning, and whatever else came out. Print again only what failed.
4. **Round 2** (the lead): the shop's proof. Then fix, as before.
5. **Order a full set.** This closes Phase 4.

Step 1 can go into 0.21 if that isn't out yet, otherwise 0.22.

## Not now
- A **printer test page** in Print Setup, for everyone. The test deck is its first draft: worth building if it proves useful here.
- Foil, spot varnish and white ink (Phase 7).

## For the lead to decide
- **Paper and printer:** Letter or A4, and whether the printer prints both sides by itself. The deck comes in both sizes, so this can wait for round 1.
- **The shop:** *proposed*, a local one with a digital press, as above. This can wait for round 2.
