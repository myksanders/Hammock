# 0007. Hammock writes its own print PDF (PDF/X-4), with LittleCMS for colour

- **Status:** Accepted — confirmed: Acrobat Preflight "Verify compliance with PDF/X-4" reports no problems
- **Date:** 2026-12-15

## Context
Print output must be PDF/X-4 in press CMYK with an embedded output profile, text as outlines (or embedded
fonts), spot-colour plates for finishes, overprint control, and raster effects at print resolution.
Skia's PDF backend is RGB-only. General-purpose .NET PDF libraries cover parts of this but not outlines,
separations and output intents together, so custom code is needed either way.

## Decision
- A dedicated print backend turns Hammock's display list into PDF/X-4 using Hammock's own small PDF writer.
- Colour management uses LittleCMS 2 (MIT) through a thin binding owned by Hammock.
- Colours in the display list carry their colour space (sRGB, CMYK, spot), so CMYK swatches pass through untouched.
- Default policies: pure black → 100% K and overprint; vectors relative colorimetric + black point
  compensation; images perceptual.

## Consequences
- Full control over everything printers care about; the spike needed ~600 lines.
- PDF/X compliance is our responsibility: automated plate checks run in CI, and Acrobat Preflight is the
  reference check before any release.
- LittleCMS native binaries must be packaged for Windows and macOS.
- Hammock needs redistributable CMYK profiles; profiles from Linux packages used in testing are GPL and not shipped.
