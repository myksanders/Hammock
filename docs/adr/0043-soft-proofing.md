# 0043. Soft-proofing by the PDF's own rules

- **Status:** Accepted
- **Date:** 2026-12-23

## Context
Phase 4 step 7 asks for View > Proof Colours: the canvas and thumbnails shown as a print profile will print them, as
Illustrator's Proof Colors does. There are two ways to do it. One runs the finished screen picture, pixel by pixel,
through the profile. The other converts each colour and each picture before drawing. They differ where the PDF's
rules (ADR 0007, `PrintColours`) do something a pixel can't know about: CMYK typed by the designer prints as typed,
pure RGB black prints as black ink alone, flat colours go relative colorimetric and pictures perceptually.

## Decision
- **Proof what the PDF holds.** `ScreenProof` converts each colour the way `PrintColours` writes it into the PDF and
  shows those inks in sRGB through the same profile. Pictures go to CMYK perceptually, as `PrintObjects` embeds them,
  then are shown. A CMYK colour is therefore shown through the profile while proofing, not with the simple formula of
  `ScreenColours`.
- **Rendering stays free of colour management.** `IRenderSources` may offer an `IColourProof`; the renderer asks it for
  every colour, and sources that proof hand over their pictures proofed. Only the App knows about profiles.
- **Screen only.** Proofing changes what `ProjectViewModel.Prepare` hands the canvas, card windows and gallery
  thumbnails. PNG export, Print Setup's preview and the PDF never proof.
- **The choice is a view setting**, not saved in the project: the View menu lists Off and the project's profiles, and
  a label beside the project's name says when the screen is proofing.
- Pictures are proofed lazily, the first time a thread draws them, and kept while the picture is.

## Consequences
- Proofed blends are worked out in sRGB between proofed stops, and transparency mixes in sRGB, where the press mixes in
  ink: close, not exact. The PDF stays the reference. (Since ADR 0051 a card with blend modes is proofed ink by ink.)
- An out-of-gamut warning (the plan's later option) would need the same per-colour conversion, so it can build on this.
