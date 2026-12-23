# 0040. Print profiles are the user's own file; LittleCMS is built from source

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
A print shop's press is described by a CMYK ICC profile. ADR 0007 decided Hammock converts RGB colours and pictures
through one with LittleCMS, and embeds it as the PDF/X-4 output intent. Phase 4, step 2 had to settle which profiles
Hammock can offer, and how LittleCMS reaches every system.

The profiles shops ask for in Europe (PSO Coated v3, PSO Uncoated v3, ISO Coated v2 and the rest) come from ECI.
Their licence lets anyone use, embed and exchange them, but they "may not be distributed, sold or altered without
written permission of ECI": Hammock may embed one in a user's PDF, but may not ship it inside the app. The CMYK
profiles bundled with Linux are GPL (ADR 0004 rules them out), and the US ones (GRACoL, SWOP) come with the same kind
of terms. Every shop can name or send the profile it wants, and ECI's are a free download.

LittleCMS is MIT, but has no NuGet package Hammock can trust for all three systems, and Windows and macOS have no
system copy (ADR 0007 noted it must be packaged).

## Decision
- **The user chooses the profile file (decision W).** Print Setup asks for a CMYK profile (step 5); Hammock reads it,
  refuses anything that isn't a CMYK output profile (saying why), and embeds the file in every PDF made with it.
  Hammock ships no CMYK profile. Without one, Hammock writes an RGB PDF, for home printers and shops that want RGB.
- **With a profile, the PDF is PDF/X-4 in CMYK** (ADR 0007): CMYK colours are written exactly as typed; RGB colours
  go through the profile relative colorimetric with black point compensation; pictures perceptually; pure RGB black
  prints as black ink alone, set to overprint so no white gap shows if plates shift; transparency blends in CMYK.
  The output intent, the Info dictionary and XMP metadata say PDF/X-4, as in the spike that passed Acrobat's check.
- **`Hammock.ColourManagement` is a project on nothing**: colours in, colours out, with Hammock's own binding to the
  dozen LittleCMS functions it uses. `Hammock.Print` uses it. (Named so, not "Colour", to stay clear of the model's
  `Colour` type.)
- **LittleCMS is built from source**: `tools/build-lcms.sh` downloads a pinned release (2.20), checks its SHA-256 and
  compiles it with the system's C compiler into the one library Hammock loads from beside the app. CI and the release
  workflow run it on Windows, macOS and Linux; on Linux the system's copy is the fallback. Its licence ships in
  `licenses/littlecms.txt`.
- **Tests use invented profiles**: `tests/Hammock.ColourManagement.Tests/TestData/make-test-profile.c` writes a
  simple CMYK printer profile (and an RGB one to be refused), committed with the source that made them. Plate checks
  split a PDF into its four inks with Ghostscript and check each ink where it matters; CI's Linux job requires them.

## Consequences
- A user must fetch a profile once before printing in CMYK; the guide points to their shop or to ECI's downloads.
  Hammock can't preview "PSO Coated v3" until the user has the file.
- Upgrading LittleCMS is a version and checksum change in one script.
- Building needs a C compiler; every CI runner has one, and a developer without one still builds (only the colour
  tests and CMYK printing then need the system's LittleCMS).
- Soft proof (step 7) and preflight (step 6) use the same profile and the same conversions.
