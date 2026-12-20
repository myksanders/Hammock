# 0018. Evaluation and rendering: a pure display list, drawn by Skia, checked with golden images

- **Status:** Accepted
- **Date:** 2026-12-20

## Context
A template (ADR 0017) must become a picture of each card, the same picture everywhere: on the canvas, in
the set gallery, in PNG exports and, in Phase 4, in the print PDF. Architecture §2 puts a display list
between the two: evaluation decides what to draw, backends decide how. Drawing code is also where bugs
hide best: a wrong gradient or a clip that leaks looks "nearly right" and no ordinary assertion notices.

## Decision
**Two new layers** (ADR 0010 amended):
- `Hammock.Evaluation` depends on the Model only and uses no graphics library. `CardEvaluator.Evaluate`
  picks the card's template (the set's template rules, ADR 0017), applies the matching variant rules in
  order, fills text with field values, drops hidden layers, and returns a `DisplayList`. It is a pure
  function: equal inputs give an equal list.
- `Hammock.Rendering` depends on Evaluation and SkiaSharp. `SkiaRenderer` draws a display list on any
  Skia canvas, or renders it to an image at a chosen dpi, with or without bleed.

**Display list v1.** A list of drawing steps in physical units, origin at the top-left trim corner, y down:
group (with optional clip), shape (rectangle, ellipse or path, with fill and stroke), project picture,
card art, text. Each step has a transform (move, then rotate and scale about that point) and an opacity.
It keeps the model's own types for paints, colours and lengths rather than copying them; pixels appear
only inside the backend. A layer's opacity is applied to the layer as a whole (a transparency group), so a
stroke never shows the fill beneath it, as in Illustrator and in PDF.

**Clipping.** A clipping group clips to its first child's outline, and that shape is also drawn, at the
bottom, with its own fill and stroke. Without paint it is a pure mask; hiding it keeps the clip.

**Pictures come from outside.** The display list names pictures (an asset path, a card ID). The caller
supplies them through `IRenderSources`, so rendering never reads files; finding, decoding and caching are
steps 6 and 7. A missing picture draws as a grey box with a cross, plainly not part of the design. A
picture's natural size comes from its resolution (300 ppi when a file doesn't say).

**Colour on screen.** sRGB is drawn as is; Adobe RGB is converted exactly (its gamma and primaries); CMYK
uses the simple formula until Phase 4's colour management converts through the output profile (ADR 0007).
Screen colour never changes what is stored.

**Text** stays as text and style in the display list. Laying it out into lines and glyphs is step 5
(ADR 0020, behind ADR 0003's interface); until then the backend leaves text out.

**Caching** comes with its users (the gallery in step 9): the list is a pure function of the template and
the card, both immutable, so an unchanged card can reuse its list and image without any hashing.

**Golden images.** `tests/Hammock.Rendering.Tests` renders invented reference cards (all art drawn in
code) and compares them with approved pictures in `Golden/`. Platforms anti-alias edges slightly
differently, so a pixel may differ by up to 8/255 per channel, and up to 0.2% of pixels by more. A larger
difference fails the test and leaves the new picture, the approved one and a highlighted difference in
`artifacts/golden/`, which CI uploads. Approving a change means running the tests with
`HAMMOCK_APPROVE_GOLDEN=1` and committing the pictures; the lead judges any picture whose look changes.

## Consequences
- The canvas (step 3), the gallery (step 9) and PNG export draw through `SkiaRenderer`, so what is edited
  is what is exported. The PDF writer (Phase 4) is a second backend for the same list.
- Every drawing feature gets a golden image, so a regression shows up as a picture, not a vague report.
- Approved pictures were made on Linux; the tolerance covers the other platforms' anti-aliasing. If a
  platform drifts further, the fix is a per-platform tolerance, not looser checks everywhere.
- A new layer kind means a new drawing step, a backend case and a golden image.
