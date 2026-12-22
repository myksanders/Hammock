# 0039. The print backend is a project on Rendering

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
ADR 0007 decided that Hammock writes its own print PDF (PDF/X-4), with LittleCMS for colour, and the spike proved the
writer. Phase 4 turns it into a product (plan step 1). It needs a home in the layers (ADR 0010), and a way to know
that a printed card looks as it does on screen.

The PDF backend draws the same display lists as `Hammock.Rendering`, and needs the same things to do it: each outline
as a path (a rounded corner or an ellipse is the same curve on screen and on paper), the pictures a card shows
(`IRenderSources` hands them out decoded, with their resolution), where a picture sits in its frame
(`PicturePlacement`), and laid-out text, which `Hammock.Text` delivers as glyph outlines (ADR 0021).

## Decision
- **`Hammock.Print` sits on Rendering** (and Model and Evaluation), beside Imaging. It reuses Rendering's outlines (now
  public) and its picture sources, so there is one definition of each shape and one way pictures are found. Its only
  package is SkiaSharp, for those shapes and to read pictures' pixels; the PDF itself is written by Hammock's own code
  (ADR 0007). The architecture tests hold it to this, and to leaving text layout to the text layer.
- **The PDF is drawn as the screen draws:** vectors stay vectors; a translucent layer becomes a transparency group (so
  a stroke doesn't show the fill under it, as on screen); gradients are PDF shadings, a midpoint off halfway drawn
  exactly as an exponential blend (ADR 0037); a gradient's translucent stops become a soft mask; pictures are written
  once per file at their own resolution, with their transparency as a soft mask; a tinted symbol paints in its text's
  colour.
- **Colours keep their space:** CMYK is written exactly as typed; sRGB stays sRGB; Adobe RGB is converted to sRGB.
  Converting through an output profile, and PDF/X-4's output intent, come with the print profiles (plan step 2).
- **Printed is checked against shown:** besides tests of the file's structure, tests print the golden-image reference
  cards, turn the PDF back into pixels with a PDF rasterizer (Poppler's `pdftoppm` or Ghostscript) and compare them
  with the screen renderer's picture. Only edges may differ. CI's Linux job installs Poppler and requires these tests
  to run; elsewhere they run when a rasterizer is installed. The rasterizers are tools CI runs, never shipped.

## Consequences
- One card per page for now, with its trim and bleed boxes; sheets of cards come with imposition (plan step 4).
- Anything new the screen learns to draw must be taught to print too; the comparison tests fail until it is.
- `Hammock.App` will use Print when export to PDF arrives (plan step 5).
