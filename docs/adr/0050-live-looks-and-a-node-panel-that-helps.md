# 0050. Live looks, and a node panel that helps

- **Status:** Accepted
- **Date:** 2026-12-24

## Context
The lead used the node panel and asked (2026-12-24) for: colours by kind of node, wire pictures that can be turned off, a
light that shows which node is slow, a "?" on each node, suggestions by type, the layer's own properties in its node, and
keywords suggested from the cards. Bevels also made the canvas lag, even on simple shapes.

The lag was measured on a card-sized shape. The canvas drew every look in full, on the thread that draws the window, each
time it changed or zoomed: a bevel took 138, 400 and 841 ms at 200, 400 and 600 %, a drop shadow up to 224 ms. A rounding
error in the kept pictures' key also made some pans redraw everything.

## Decision
- **Looks on a canvas are live** (`LiveLooks`). A look that is kept, or quick enough for the frame, is drawn exactly.
  Otherwise the canvas shows its picture at another zoom, or a coarse draft, and the exact one is drawn in the background
  and swapped in. Only a canvas gets this: export, print, thumbnails and symbols use the same sources without a `Live`
  pass and always wait, so a draft can never reach a file.
- **The engine only redraws what changed.** Node pictures are kept between drawings and reused where the effect below is
  equal; pixel loops run over all cores; big looks are cut in tiles. The exact pixels are unchanged (golden images).
- **The light is each node's own time** in the last exact drawing: every picture the node made, without those it was given,
  so a group shows all that is inside it. Amber starts at 5 ms and red at one 60 Hz frame. It is a measurement on this
  computer at this zoom, never saved.
- **Suggestions come from the catalogue's types**, with a short list of what usually follows each kind. Only what
  `NodeCatalogue.CanConnect` accepts is offered. Adding one wires it in the same undo step; after a selected node it goes
  into the existing wire and moves what follows over.
- **The Layer node's properties are live outputs, not copied defaults.** Copies would go stale when the layer changes and
  leave two places that both claim to be the fill. Rules and bindings have been applied, so they are the card's own.
  They are new outputs of an existing kind: an older Hammock passes through what it doesn't know (ADR 0044), so the format
  number stays.
- **Wire pictures are drawn in the background**, only where an effect changed, and not at all when turned off. That choice
  and the words dismissed as keywords are preferences, outside projects.
- **Keyword suggestions are guesses from the card data alone** (`KeywordSuggestions`): explained in brackets, chosen in a
  list field and used in text, bold, on a line of their own, or capitalised mid-sentence; the last three need two cards.
  Card names and the choices of single-choice fields are left out. A keyword is only ever added by a click.
- **A card never explains a keyword twice** (changes ADR 0031): where the card's own words follow a keyword with a bracket of
  three words or more, its reminder isn't added. Otherwise accepting a suggestion would double the text it came from.
- **Direct selection bends curves.** Dragging a curve of a selected path moves the two handles that shape it; a straight
  piece moves, or bends with Alt. A smooth point stays smooth; handles already broken apart stay apart.

## Consequences
- While dragging, a heavy look is briefly soft. On the test machine the canvas's median repaint fell to about 16–21 ms,
  with the sharp picture 0.1–0.55 s after stopping.
- Drawing is still on the CPU. If big looks need more, the same split lets the exact drawing move to the GPU later.
- New node kinds need help text (`NodeHelp_<kind>`) and are checked for it by a test.
- Pressing the edge of a selected path no longer drags the whole layer with direct selection: drag inside it, or use the
  Selection tool.
