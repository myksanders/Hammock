# 0046. Drawing and printing looks

- **Status:** Accepted
- **Date:** 2026-12-23

## Context
Phase 5 step 3 draws a layer's look (ADR 0044) everywhere a card is drawn: the canvas, thumbnails, card windows, PNG
export and the print PDF. On screen everything is pixels already. Print is different: the plan's decision D says soft
results print as pictures at the print setup's resolution while shapes and text stay vector, and a print shop expects
a shadow in a named CMYK colour to come out in exactly those inks, not in whatever a picture's conversion gives.

## Decision
- **A looked layer is one drawing step, `EffectOp`**, holding the layer's own drawing and the effect worked out for
  the card. The effect stays a description (blur 0.8 mm, offset, fill with a colour…) in physical units; whoever
  draws turns it into pixels at their own resolution. A look that leaves the layer as it is draws as no look at all.
- **On screen** the effect becomes a Skia image filter applied to a layer the drawing is painted into: blur is a
  Gaussian whose spread is half the radius, offset is a move, alpha keeps coverage, fill replaces colour while keeping
  coverage, blends use Skia's blend modes. Fill colours go through the soft proof like every other colour.
- **In print the effect is split** (`EffectParts`): a normal blend at full strength whose one side is the layer as it
  is and whose other side does not keep it is peeled into a picture *under* (a shadow) or *over* (a glow) the layer,
  and the layer itself is printed as usual, in vectors. Anything else (a blurred layer, a layer multiplied onto its
  shadow) prints whole as one picture.
- **A picture that is one colour prints in that colour's exact inks.** A soft part shaped "fill with colour" becomes
  a grey soft mask of its coverage, drawn at the print setup's resolution, through which a rectangle is filled with
  the colour as any shape would be (typed CMYK keeps its inks; RGB goes through the profile; pure black overprints).
  Other soft parts are drawn in RGB and converted like any picture.
- **Soft pictures cover only what they can reach**: the layer's drawn box grown by the effect's reach (one and a half
  blur radii, plus any offset), cut to what shows on the page, so a small shadow never makes a page-sized picture.
- **Built-in recipes are code**, beside the node catalogue, named in the user's language, offered in Add node under
  "Effects" and added as groups like the person's own recipes (ADR 0045). The first is Drop shadow.

## Consequences
- The PDF of a card with a drop shadow keeps its text and shapes sharp and editable in a prepress tool, with the
  shadow in the expected ink. A comparison test turns the PDF back into pixels and checks it against the screen.
- Effects that change the layer itself (blur, colour adjustment) print the layer as a picture: correct, but no longer
  vector. Later steps can add more split cases where they matter.
- Each new picture node needs a screen filter, a reach and, when it has a single-ink form, a print form.
- The canvas draws looks every frame; if that proves slow on big cards, a per-layer picture cache is the next step.
