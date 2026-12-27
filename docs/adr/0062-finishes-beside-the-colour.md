# 0062. Finishes: foil, gloss and height beside a card's colours

- **Status:** Accepted
- **Date:** 2026-12-27

## Context
The [finishes plan](../plans/finishes.md) gives cards real foil, varnish and height: for a 3D program, for a card to tilt in Hammock, and one day for a print shop's
plates. All of them need the same thing: beside a card's colours, pictures of how much foil, gloss and height it has at each point, that follow the card's data as
everything else does.

## Decision
- **A finish is a picture in grey, white being more**, worked out per card from the same drawing steps as the colours. A step (`DrawOp`) says what it brings
  (`StepFinish`), and `DisplayList.Finishes` holds the project's stock and light, or null when nothing on the card is finished. A card without finishes takes the same path as
  before and draws the same bytes.
- **Two ways to set one.** A layer has a **Finish** row (`LayerFinish`: foil, gloss, raised, in any mix) that covers what the layer covers. The Look node has three
  more inputs, *Foil*, *Gloss* and *Height*, that take any picture. What is wired wins over the row, for that finish only. A rule can change the row (`SetFinish`).
- **Layers above cover foil and gloss** (decision C of the plan), by as much as they show. They let it through if the layer says so (**Let finishes through**), if it blends (Multiply
  tints what is beneath, so it can't be opaque), or if its look draws nothing: then it is a finish without ink. That a new layer covers is the lead's decision (2026-12-27).
- **Heights add up and are never covered.** The plan said a layer above would flatten what is beneath. It doesn't: ink has no thickness, and a die presses the whole
  sheet after printing. With flattening, plain text on a raised panel would have cut its letters out of the panel. The sum is held between flat and full.
- **The row's Raised is half the full height**, rounded off at the layer's edges. At full height a raised title on a raised panel would vanish into it, as both would be at the top.
  A look can use all of it.
- **The stock is the project's** (`ProjectFinishes`): the kind of foil, its colour or holographic pattern, and how high fully raised stands. It is one sheet of foil and one press.
- **Showing them is an effect of the whole card.** The masks (`FinishPicture`) and the light they mirror (`FinishLight`) are effects as looks are, so the caches, the
  background drawing of a canvas (ADR 0050) and the drawing of a part all work as they did. `IRenderSources.Finishes` says what shows. Its default is
  the ink alone, so exports, print and proofs can't show a sheen by accident: only what draws for the screen asks for it.
- **Foil on screen multiplies the ink** by a still studio, in the foil's colour: metal tints what it mirrors, white shows it bare and black stays black. **Gloss lays white
  over the ink**, as varnish mirrors light over any colour. **Height is lit** from the project's light.
- **Holographic patterns are worked out in `FoilFacets`**, in C# and in millimetres, not in a shader or by random numbers: the canvas, the maps for 3D and the 3D window must
  have the same crack in the same place, on every system.
- It is **project format 20**. Everything new is left out of the files while it is as it always was.

## Consequences
- A layer that is a white rectangle in Multiply brings foil over everything beneath it without changing a colour.
- Without a foil plate, PDFs and PNG files show a finished card's ink alone. The guide and the export window say so.
- The sheen costs about half a second the first time a card at 200 pixels per inch is drawn with all three finishes, and is kept until the card changes.
- Symbols drawn in text (ADR 0038) have no finishes of their own; they take those of the text they stand in.
