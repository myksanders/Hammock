# Print test

Nine cards that show how well a printer, a print shop or Hammock itself did: one sheet, with a question on each card. The plan behind it, and
what we want to learn: [docs/plans/print-test.md](../docs/plans/print-test.md).

- `project/` — the deck, an ordinary Hammock project. Open it in Hammock to look at it, change it or export it.
- `result-sheet.html` — a page to fill in for each print. Open it in a browser and print it, on Letter or A4.

Everything here was made for Hammock and may be shared. The pictures on card 8 come from `tools/draw-print-test-pictures.py`, and the licences of the
fonts in `project/fonts` are in [layouts/licences](../layouts/licences).

## Printing it at home
1. Open `project` in Hammock, choose **Print Setup**, and pick the setup for your paper: **Letter, cards touching** or **A4, cards touching**.
   Preflight lists the low-resolution pictures and thin lines. They are there on purpose, so export anyway.
2. Print the PDF at **actual size** (100 %, not "fit to page"), on **both sides**, flipped on the **long edge**. Try plain paper first.
3. **Before cutting**, measure both lines on card 1, and push a pin through the middle of card 2. If the hole is off the middle on the back, type
   the distance into **Nudge backs right** and **Nudge backs down**, and print again. For left or up, type it with a minus.
4. Cut the cards and answer the rest of the result sheet, in daylight, with the cards open in Hammock beside you.

The other setups:
| Setup | What for |
|---|---|
| Letter, shorter marks | If the marks at the top and bottom of a Letter sheet were cut off |
| Letter, with gaps; A4, with gaps | Two cuts between cards instead of one: is that easier? |
| Print shop, one card per page | For a print shop: the front and back of each card, with bleed. Choose the shop's profile first |

## The cards
| Card | Question |
|---|---|
| 1 Ruler | Is it actual size? The lines are 80 mm and 50 mm long, between the outer edges of their end marks |
| 2 Target | How far did the cut stray, and how far apart are front and back? Rings and edge lines every 0.5 mm; the red line is the cut |
| 3, 4 Small text | How small can text be, dark on light and light on dark? 9 to 4 pt |
| 5 Lines | What is the thinnest line that holds? 2 to 0.1 pt |
| 6 Colours | Do the starting layouts' colours match the screen? The bottom row can't be reached with ink on paper |
| 7 Greys and blacks | Do light and dark steps stay apart, and are gradients smooth? The second black is typed in inks: 60, 40, 40 and 100 % |
| 8 Pictures | From which resolution on does a picture get no better? |
| 9 Looks | Do shadows, glows, bevels, outlines, blend modes and symbols print as shown? |

The lengths, the crop marks and the cuts are measured in the exported PDF by a test (`PrintTestDeckTests`). So if a length is wrong on paper, the
scaling happened after Hammock.
