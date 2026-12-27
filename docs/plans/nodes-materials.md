# Nodes 1 of 2: materials, and the recipe cards

> Status: **agreed**, 2026-12-27: the lead asked for this batch, the recipe cards and the
> [geometry nodes](nodes-geometry.md), all in **one pull request**. This part is built first. Builds on
> [Phase 5](phase-5.md) and ADRs 0044 to 0051.

![Foil, halftone, worn ink, letterpress, brushed metal and texture, as sketches](nodes-materials.png)

*Sketches of the aim, drawn outside Hammock. The real ones come out of the nodes and are judged against these.*

## Goal
The nodes shape edges, light and colour well, but everything starts from the layer itself: nothing can bring in a
surface, bend a picture or draw a pattern. This batch adds **material**. As before, each new effect is a recipe that can
be opened and taken apart, never a black box.

**Exit:** the six materials above are ready-made effects made only of catalogue nodes, look as good as the sketches on
screen and in the PDF, and every ready-made effect has a recipe card.

## Decisions
- **A. Materials are worked out, not photographed.** The ready-made effects use no picture files, so they weigh nothing, fit
  every size, differ from card to card and need no licences. Your own textures come in through the Picture file node.
- **B. Fewer, stronger nodes.** Where a node we have can learn something, it does (Noise, Gradient, Gradient map, Blend). A new
  kind is only for a new idea.
- **C. Old looks don't change.** Every new input's default gives exactly today's picture; the golden pictures prove it.
- **D. The effect is called "Faux foil", key `faux-foil`: printed colour that looks like foil.** The guide says so. The plain name is kept for real foil,
  a mask exported as its own print plate, in a later batch (the lead, 2026-12-27). Foil stamping itself is a print shop's job and isn't
  part of this.

## The nodes
Lengths are physical, angles run as in the Gradient node, and random things take **Seed** and **Per card** as in Noise.

| Node | New? | Does |
|---|---|---|
| **Picture file** `picture.file` | new | A picture from the project's assets: *cover*, *stretch* or *tile*, with Size (tile), Angle and X/Y |
| **Card art** `picture.art` | new | The card's own art, fitted the same way; nothing when the card has none |
| **Warp** `picture.warp` | new | Moves each point of Picture by how light **By** is there, up to Amount; middle grey moves nothing. *Both ways* (across and down use different parts of By), *along an angle*, or *by its slope* (By's normals: glass, water) |
| **Transform** `picture.transform` | new | Scale across and down, Turn, Mirror, about the layer's middle or a corner |
| **Pattern** `picture.pattern` | new | *Lines, dots, checks, hexagons, rays, weave*: Size, Angle, Thickness. A **Tone** picture sets the thickness point by point, which is halftone and engraving. *Crisp*, or *rounded* for use as height |
| **Streak blur** `picture.streak-blur` | new | Blurs *along an angle*, *around the middle* or *out from it* |
| **Map range** `value.map-range` | new | A number from one range to another ("cost 1 to 10" into "0 to 100"), held within it unless told not to |
| Noise | more | **Stretch** and **Angle** (grain, brushing); two kinds: *fibres* (paper) and *scratches* |
| Gradient | more | **More colours** between Start and End; styles *around* and *diamond*; Repeat and Shift |
| Gradient map | more | **More colours** (Midtones then isn't used); Repeat and Shift, which make a rainbow run over a relief |
| Blend | more | The seven modes layers have and it lacks: hard light, difference, exclusion, hue, saturation, colour, luminosity |

**More colours** is a new kind of setting: a list of colours with places, edited on a bar in the side panel (click to add, drag to
move, drag off to remove). It isn't a wire. If a layer gradient's editor can be shared, use that one.

In the panel: **copy, cut and paste nodes** (Ctrl+C, X, V) between layers, groups and templates of the project, with the wires
among them, pasted at the pointer. Pasting is one undo step.

## The ready-made effects
| Effect | On the group | How |
|---|---|---|
| **Faux foil** | Colours (gold, silver, rainbow: *Colours* is a gradient inside), Shift, Relief, Shine, Shared light | distance → height → light, and the same height through a repeating gradient map |
| **Halftone** | Ink, Size, Angle, Strength | the layer's own darkness as Tone in Pattern |
| **Worn ink** | Wear, Roughness, Grain, Seed, Per card | warp by noise for the edge; two sizes of noise as a mask. At the default a word of 7 pt or more stays readable |
| **Letterpress** | Depth, Paper grain, Shared light | the edge pressed *into* fibres, lit from the shared light |
| **Brushed metal** | Colour, Grain, Brushing (*straight* or *round*), Edge, Shared light | stretched noise, streak blur, an *around* gradient for the shine, a narrow bevel |
| **Cloth** | Colour, Weave size, Folds, Shared light | weave as height, with large soft noise for folds |

If one can't be built from the catalogue, the catalogue is wrong: fix the node, not the recipe.

## The recipe cards
A deck that shows what every ready-made effect does. **Show, don't tell:** no explanations on the cards.

- **Front:** one simple, bold illustration whose subject *needs* the effect, with the effect on it, and its name. Flat
  shapes, a few colours, one style for the whole deck, so the effect is what stands out.
- **Back: the recipe.** The same illustration, small, step by step from plain to finished: three to five little pictures
  with the real nodes added one at a time. A step's node name is its only text. Steps that can't be seen alone (Number,
  Direction) are left out.
- Everything is drawn by Hammock with live looks, so the deck also tests the effects. The front uses the ready-made effect itself, with its settings
  on the group. Open the look on any card and there it is, to copy.

| Card | Shows it on | Card | Shows it on |
|---|---|---|---|
| Drop shadow | A kite high above a field | Gradient overlay | Mountains at sunset |
| Inner shadow | A keyhole cut in a door | Outline | A fox as a die-cut sticker |
| Outer glow | A lantern at night | Inner outline | A pilot's badge |
| Inner glow | A crystal lit from within | Faux foil | A beetle |
| Bevel | A bar of chocolate | Halftone | A comic burst |
| Emboss | A wax seal | Worn ink | A rubber stamp |
| Colour adjust | One chameleon, four moods | Letterpress | A fern in thick paper |
| Colour overlay | Birds as silhouettes | Brushed metal | A gear |
| | | Cloth | A sail |

- The geometry part adds its own cards to the same deck.
- **Where:** `recipe-cards/project`, an ordinary project at poker size, one template a card, with home print setups for Letter and A4.
  It has no picture files, and only fonts the starting layouts already ship.
- **Made by a tool in the repository** (`tools/recipe-cards/`), so a new effect gets its card by adding an
  illustration and a line. The tool isn't shipped. The deck is.
- **In the app:** **Help > Recipe Cards** opens a copy, as the example project does, never the shipped one.
- A test fails when a ready-made effect has no card, when a card's look isn't the ready-made effect, or when a card has a problem, overset
  text or a missing font.

## Steps
1. ✅ **Read first**, and mark each step below ✅ with a line on how it went as it lands.
2. ✅ **Settings and format 19:** the picture-file and gradient settings; migration and golden files; the recipe file's next format.
   A picture used only by a look counts as used wherever assets are gathered (cleaning up, templates and layouts taken to another project,
   missing-file checks). A shared recipe that uses a picture file: the file isn't carried, and the
   recipient's node says which picture is missing. **ADR 0059** covers this and the catalogue's new parts.
   *Done: a value now says which colours it holds, so swatches in a row of colours came along everywhere without rules of their own.*
3. ✅ **The nodes**, each with a golden picture, help text, a colour and suggestions. Measure each at canvas size and at 300 ppi; a
   node slower than Distance from edge at the same size needs a better method before going on.
   *Done. A whole poker card at 300 ppi takes 30 to 75 ms a node, where Distance from edge takes 60. Two needed a better method: pictures
   are laid by all cores (240 ms to 75), and streaks around or out from the middle are added up along circles and rays (3.1 s to 0.2).
   Still slower than the distance, over a texture that fills the card: a warp (about 90 ms) and a long streak (100 to 200 ms, half of it the
   texture itself, drawn further out as well). On an ordinary layer both are quicker than it.
   A texture without an edge of its own isn't pushed past the layer by a warp or streak: there is no edge to push.*
4. ✅ **The panel:** the gradient bar, the picture chooser, copy and paste.
   *Done. The bar sits right under the colours at its ends, and a colour added is the one the bar already had there, so nothing jumps.
   Copying a whole look (Ctrl+A, Ctrl+C) and pasting it on a layer without one gives that layer the look, in one undo step.*
5. ✅ **The six effects**, compared side by side with the sketches, on screen and in the exported PDF.
   *Done. What changed from the table above: Faux foil's colours follow the light each slope catches rather than the height, which gives the sketch's facets and
   also works on flat shapes. Cloth keeps the layer's own colours, and Colour tints them, so art can be printed on cloth. A letterpress layer larger
   than the card is the paper itself. Settings that choose (gold, silver, rainbow; straight, round) are words, so a card field can choose, with a
   list beside the box in the panel. The PDF showed grey specks in white ink with holes: see-through pixels beside an edge now hold its colour.*
6. ✅ **The recipe cards:** the tool, the deck, Help, the tests.
   *Done: seventeen cards, and ADR 0060. Backs show three to five pictures, two for Colour adjust, which is one node; steps that looked the same as the one before were
   left out. The keyhole card showed that inner shadows moved far were cut off in a straight line: what has no edge now blurs and moves in from past the drawn area.*
7. ✅ **The guide:** nodes, effects, keys, *What's new*, and a page or section for the recipe cards, with pictures from the deck.

## Watch for
- **Reach:** a warp reaches as far as its Amount, and a transform wherever it moves the picture. `EffectMeasure.Reach` must know, or edges are cut off.
- **Same at every size:** patterns, warps and streaks must look the same at 60 ppi and 300 ppi. A pattern finer than the pixels
  must fade to its average grey, not shimmer.
- **Same on every card and computer:** randomness comes only from `Seeds`. No clock, no floating-point differences between systems beyond what the
  golden pictures allow.
- **Print:** these looks change the layer, so they print as pictures at the setup's resolution. Preflight's resolution and time notes must
  count the new nodes. Text under Worn ink or Halftone is no longer sharp vector text; the guide says so.
- **Proofing** and CMYK colours go through the same code as today's Gradient map; nothing new may turn a CMYK swatch into RGB where today's nodes don't.

## Not in this batch
Linked looks shared by several templates, looks on a whole card or folder, another layer as an input, a full curves editor,
notes in the panel, the card's place in the set. Linked looks are the first of these to plan next.
