# 0047. The look pipeline and the node catalogue

- **Status:** Accepted
- **Date:** 2026-12-23

## Context
Phase 5 step 4 widens the look graph (ADR 0044) from a handful of nodes to the full catalogue: blur, grow and shrink,
distance from edge, height to normal, light, noise, colour adjustments, masks, composites, shapes and logic. ADR 0046
drew looks as one Skia image filter per effect and noted that a picture cache would follow if needed. Many of the new
nodes don't fit an image filter (a distance field, noise placed on the card, a normal map), lighting needs a light the
whole project agrees on, random things must be the same every time a card is drawn, and the plan's decision D wants
shapes to stay vectors in print.

## Decision
- **A look is drawn node by node into pictures of one area at one resolution** (`EffectRaster`). Each node's inputs
  are drawn first, then the node works on their pixels with whatever suits it: a Skia filter (blur, offset), an SkSL
  colour filter compiled once (levels, curves, hue/saturation, threshold, gradient map, light), Skia blend modes
  (blend, mask, composite), or plain arithmetic (grow and shrink and distance on an exact Euclidean distance
  transform, height to normal by Sobel slopes, noise). All pictures of a render are the same size, so nodes combine
  pixel for pixel; a node used twice is drawn once. Sizes stay in points until here, so a look is the same at every
  resolution. Colour work is done on unpremultiplied values, so half-covered edges keep their colour.
- **Drawn looks are kept** (`LookPictures`): a cache of up to 256 MB, keyed by the effect, the layer's drawing, the
  area, the scale, the proof and the sources used, so redrawing the canvas draws an unchanged look once. On screen
  the area is snapped to whole device pixels and the picture drawn without resampling, so a look that changes nothing
  draws exactly as the layer alone. Very large looks are cut to what shows. A kept picture is lent to each drawing
  and freed as soon as it is dropped and no drawing holds it, never left to the garbage collector: Skia doesn't hold
  a picture it is drawing, so a finalizer freeing one on another thread could crash the app mid-drawing.
- **Shapes are a second kind of flow.** The layer in node gives the layer's outline as a shape (a shape's path, a
  text's letters, a picture's frame); shape nodes (offset, round corners, combine, outline) describe new outlines from
  it, and *Fill shape* turns one into a picture. Outlines are built with Skia's path operations, the same paths on
  screen and in print. In the PDF a filled shape that the split of ADR 0046 places under or over the layer prints as
  a real path in its colour's own ink; only soft parts become pictures.
- **The project has one light** (format 15, `Project.Light`, angle 120° and altitude 30° to start), as Photoshop's
  global light. A light node uses it unless told otherwise, and its angle and altitude rows then edit the project's
  light, in one undoable step, so every bevel on every card moves together.
- **Randomness is seeded by the card.** Noise and random nodes take a seed from FNV-1a over the card's ID and the
  node's seed setting (or the seed alone, when the node is the same on every card). Noise is hashed with integers and
  placed in card coordinates, so it is the same on every computer, at every zoom, on screen and in print.
- **Logic picks values per card**: compare (numbers or text), switch by yes or no, and choose by a key text among four
  cases, for each kind of value. Colours mix only within a kind: RGB with RGB, CMYK with CMYK. Mixing across kinds
  needs a print profile the graph doesn't have, so that node passes its input through and says why.
- **Every node that gives a picture or a shape has a golden picture**, drawn from the catalogue, so a new kind fails
  the tests until it has one.

## Consequences
- Any node can be written as pixels in, pixels out, without fitting Skia's filter model; arithmetic nodes are slower
  than filters, which the cache and the cut to what shows keep in hand.
- Print gets sharp mats, rings and outer strokes made by looks, in exact inks, while bevels, glows and textures print
  as pictures at the setup's resolution.
- The project light adds a format change (15) and a project-wide setting edited from inside the node panel.
- Seeds tied to card IDs mean a card copied to a new ID gets different noise; one kept by "the same on every card"
  does not.

## Update, 24 December 2026: shown as "Shared light"

The lead changed a bevel's angle, saw other layers move, and took it for a bug: "Project light" didn't say it was
shared, and nodes showed their own unused angle. The feature stays, on by default, but it is shown as **Shared light**
(files keep the name "Project light"), nodes show the light they really use with a sun beside it, the panel says how
many other layers move, and an effect given its own light starts from where the shared one is.

## Update, 27 December 2026: edges are found between pixels

Grow and shrink measured from pixel centre to pixel centre, so an edge that is almost level or upright moved in steps of a whole
pixel. Distance from edge already placed the edge inside its pixel (Gustavson and Strand's anti-aliased distance transform), but
still stepped by up to half a pixel. All three now share one field (`EdgeField`), which

- takes the edge's place from every pixel it crosses, not only from those that are half covered or more;
- follows the edge sideways from the nearest pixel, as on an almost level edge the pixel that knows best can be several along;
- reads a soft edge (enlarged art, a blur) from how steeply its coverage changes, since one pixel's coverage says little there.

The exact transform still finds the nearest covered pixel, whose colour grow copies. For grow and shrink only the pixels close
to where the edge lands are measured this way, so drawing takes about as long as before.
