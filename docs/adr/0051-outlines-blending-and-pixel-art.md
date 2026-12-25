# 0051. Outlines around text, blend modes, and pixel art (format 16)

- **Status:** Accepted
- **Date:** 2026-12-24

## Context
Cards the lead wants to be able to recreate use outlined words and layer blend modes again and again, and crisp pixel
art now and then. Hammock had none of the three on layers: text had no outline, only a look's Blend node could mix
pictures, and every enlarged picture was smoothed.

Blend modes raise a question the others don't. A print PDF with a CMYK profile mixes its layers **ink by ink**, while a
screen mixes red, green and blue. Measured over 144 pairs of colours and two profiles, as the median colour difference
(dE76, where about 2 is just visible): Multiply 1 to 6, Darken 6, Overlay and Hard light 12 to 18, Colour dodge 14 to
29, Difference and Exclusion about 50. A soft proof that converts each colour and then mixes in RGB, as ADR 0043 has
it, would show a card quite unlike the one that prints.

## Decision
- **An outline around text sits behind the letters**, its full width showing beyond their edge. It is drawn first, at
  twice the width, so a thick one never eats into the letters and overlapping letters don't show each other's edges. A shape's
  outline stays centred on its edge. Symbols in text and the rules between paragraphs get none. It prints as vectors in its
  colour's own inks, and its colour can come from a card field or a variant rule, as a shape's can. The Outline effect for
  cut-out art sits behind the layer too; Inner outline goes just inside the edge.
- **Every layer, group and folder has a blend mode**: the sixteen that PDF and Illustrator share, so print keeps layers as
  they are. A layer with a look blends as a whole. A group at Normal and 100 % is only a folder: what is in it blends
  with what is beneath the group. Any other mode, or an opacity, makes it one picture first, on its own.
- **The card blends by itself.** It is drawn apart from what surrounds it, so neither the pasteboard nor white paper takes
  part: over bare paper a layer keeps its own colour. That is what a PDF page does, and Illustrator's empty artboard.
- **Soft proof mixes in ink.** When something blends, the card is drawn as inks twice: once as the light cyan, magenta and yellow
  leave, once as the light black leaves. PDF defines its modes on just those amounts, so Skia's modes do the work;
  black takes no part in Hue, Saturation and Colour, and follows the upper layer in Luminosity. The two are put together and shown
  through the profile. Soft parts of looks are made in RGB and then turned into inks, as the PDF embeds them. A test
  separates a card with every mode with Ghostscript and compares: away from edges, 99.5 % of it is within 12 levels of 255.
- **Rendering still knows no colour management.** Sources that proof may offer `IInks` (colour to ink, picture to ink, ink to
  screen); the App's `ScreenProof` implements it with the profile. A card on which nothing blends is proofed as before.
- **Pixel art is a choice on pictures and art frames.** Enlarged, its pixels stay hard squares; made smaller, it is smoothed like
  any picture, or it would sparkle. For print it is first enlarged a whole number of times, to at least the setup's
  resolution, and marked not to be smoothed, so nothing downstream can soften it. It gets no low-resolution warning.
- **Preflight** warns about outlines under 0.25 pt, and notes how many layers blend when a CMYK profile is chosen.
- **Format 16** adds `blend` to layers, `stroke` to text and `scaling` to pictures and art frames, each left out when it is
  the usual one. Migrating from 15 changes nothing.

## Consequences
- With a CMYK profile, blended colours differ between the plain screen and paper. Proof Colours shows the paper.
- Proofing a card that blends draws it twice and converts every pixel; it is not kept, so the canvas works harder then.
- A blended layer prints as a group, so pure black inside it overprints only what is in the group, not the card beneath.
