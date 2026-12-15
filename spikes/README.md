# Phase 0 spikes

Spikes answer one risky question each, fast. Code here may be rough; what matters is the finding,
which is recorded below and in an ADR. Nothing in `spikes/` is shipped.

| Spike | Status | Decision |
|---|---|---|
| [Text layout](#text-layout-spike) | ✅ Done | [ADR 0003](../docs/adr/0003-compose-text-layout.md): Route A (Avalonia text formatter) |
| [Print PDF](#print-pdf-spike) (CMYK, PDF/X-4) | ✅ Done — passes Acrobat Preflight PDF/X-4 | [ADR 0007](../docs/adr/0007-own-print-pdf-writer.md): Hammock's own PDF/X-4 writer + LittleCMS |
| Document model + undo at scale | ⏳ | — |
| Avalonia canvas performance | ⏳ | — |

## Running a spike

```bash
spikes/assets/fonts/fetch-fonts.sh
dotnet run --project spikes/TextLayout -- --route both
dotnet run --project spikes/PrintPdf                     # Linux: needs liblcms2-2 and colord-data
python3 -I spikes/PrintPdf/verify/plates.py spikes/out/print/single-card.pdf spikes/out/print/plates
```

Output goes to `spikes/out/` (git-ignored): a PNG per card at 300 dpi, a vector `cards.pdf`,
a `contact-sheet.png` and a `report.md`, per route. With a CSV in `private/` the spike uses your real
cards; otherwise it uses `spikes/assets/sample-cards.csv`. CI runs it on Windows, macOS and Linux and
attaches the sample output to each run.

## Text layout spike

**Question:** can we get production-quality card text (keyword styling, inline symbols, fitting,
overset, any language) *without* writing a text engine from scratch?

**Setup:** a stand-in poker-size template; the shared Text Rules pipeline; two layout routes behind one
interface (`ITextLayoutRoute`), both producing the same display list, drawn by the same renderer to PNG
and PDF. Tested on all 113 real Veritas cards, the sample cards, plus Arabic and Japanese cards.

### Text Rules (shared by both routes)
In order: normalize whitespace → reminder text in parentheses → italic → `(x)`/`X` placeholders →
placeholder symbol → `ATK`/`REP`/`DMG` and `{Name}` → inline SVG symbols → glossary keywords → bold →
"quoted card names" → small-caps references, with lists split ("A, B, and C") and broken references
flagged with the closest match.

On the real set it found both broken cross-references (“End Up”, “Others' Sentences”) and one unknown
symbol (`{Flying}`), and needed no manual styling on any card.

### Results

| | Route A — Avalonia TextFormatter | Route B — HarfBuzz + own layout |
|---|---|---|
| Code we own | ~250 lines (runs in, lines out) | ~400 lines (+ bidi still missing) |
| Latin, keywords, symbols, small caps | ✅ | ✅ |
| Shrink-to-fit, overset detection | ✅ | ✅ |
| Japanese (font fallback, CJK line breaks) | ✅ | ✅ |
| Arabic (right-to-left) | ✅ correct, including mixed punctuation | ⚠️ only pure right-to-left paragraphs; mixed direction needs a bidi algorithm we'd have to write |
| Speed, 115 cards incl. fitting | ~260 ms (2.2 ms/card) | ~120 ms (1 ms/card) |
| Same output to PNG and PDF | ✅ via Hammock's display list | ✅ |
| Agreement | Within 0.1 pt fitted size on every card | |

### Findings
1. **Route A wins** on correctness for the least code: Avalonia supplies shaping, Unicode line breaking,
   full bidi and font fallback; Hammock supplies runs and symbols and converts lines to its display list.
2. **Keep the seam.** Layout sits behind an interface and outputs Hammock's display list, so Route B
   (kept here as reference) or another engine can replace it if Avalonia's text API changes
   (it changed between Avalonia 11 and 12).
3. **One SkiaSharp version per app.** Avalonia 12.2 pins SkiaSharp 3.119; newer graphics packages want
   SkiaSharp 4. Every package must follow Avalonia's version. See ADR 0006.
4. **Font files matter.** The Google Fonts web copies of Source Serif 4 strip OpenType features
   (no small caps). Hammock should warn when a style asks for a feature the font lacks (preflight item).
5. **Fonts load from project files**, never the system, so the same card renders identically everywhere.
6. **Symbols as inline objects** work in both routes: sized from the text size, centred on lowercase
   height, never separated from a preceding `+` or `-` at a line break.

### Not covered (later phases)
Hyphenation, justification, per-card manual overrides, text on a path, editing text on the canvas.

## Print PDF spike

**Question:** can Hammock produce files a commercial printer accepts: CMYK with a colour profile,
PDF/X-4, bleed and crop marks, text as outlines, raster effects at print resolution, special-finish plates?

**Setup:** the same display list and card template as the text spike, now with colours that carry their
colour space (`Ink`: sRGB, CMYK or a named spot ink), 3 mm bleed, placed artwork, a glow behind the card
name and a foil border. A new PDF backend writes PDF/X-4; a LittleCMS binding does the colour conversion
(FOGRA39 profile for the test). Output: `cards-print.pdf` (9 real cards), `single-card.pdf`,
`proof-comparison.png`, and plate separations from Ghostscript.

### What the PDF contains
| Requirement | How | Verified by |
|---|---|---|
| PDF/X-4 identification | XMP metadata + Info, PDF 1.6, document ID, `Trapped` | qpdf; **Acrobat Preflight PDF/X-4: no problems** |
| Output intent | Embedded CMYK ICC profile, condition `FOGRA39` | pdfinfo |
| Trim / bleed | TrimBox 63 × 88 mm, BleedBox +3 mm, background runs into the bleed | pdfinfo, render |
| Crop marks + slug | Registration colour (`All` separation), outside the bleed | plate check: marks on every plate |
| Text as outlines | Exact glyph outlines from the font files; no fonts in the PDF | pdffonts: none |
| Black text | 100% K only, **overprinting** (no white halos if plates shift) | plate check: no text on C/M/Y, paper tint intact under text |
| Designer CMYK swatches | Passed through unchanged | content stream |
| sRGB colours and artwork | Converted by ICC: relative colorimetric for vectors, perceptual for images | soft proof |
| Symbols | Real vectors from the SVG model; colours converted | render at 600 dpi |
| Glow | Rendered at 300 dpi as a soft mask over solid CMYK; radius in mm | render at 600 dpi |
| Foil | `Separation /Foil` spot plate, overprinting | plate check: foil only inside the trim |

All six automated plate checks pass; CI re-runs them on every push.

**Acrobat Preflight (Acrobat 26.003, Preflight 18.6), first run — profile "Convert to PDF/X-1a (Coated FOGRA39)":**
Acrobat recognised the file as PDF/X-4 with exactly five plates (Cyan, Magenta, Yellow, Black, Foil), and
found no RGB objects and no missing page boxes. The only three errors are rules of PDF/X-1a, the older
standard that bans transparency: the PDF/X version entry, soft masks (the glow), and transparency groups.
They are expected for an X-4 file.

**Acrobat Preflight, "Verify compliance with PDF/X-4": no problems found** (2026-12-15).

### Findings
1. **Owning the writer was the right size of job.** About 600 lines for PDF objects, content operators,
   page boxes, separations, soft masks, output intent and XMP. General PDF libraries would still need
   custom code for outlines, spot plates and output intents. See ADR 0007.
2. **Colours must carry their colour space** in the display list (now done: `Ink`). Otherwise a designer's
   CMYK swatch would be round-tripped through RGB and changed.
3. **Soft proof by default.** The plain RGB preview shows greens and blues no press can print; the soft
   proof shows the truth. Hammock's canvas should default to soft proof for print projects.
4. **Overprint black text** by default (policy setting), as prepress houses expect.
5. **Total ink coverage**: artwork converted through the profile respects the press ink limit automatically;
   hand-picked CMYK swatches do not. Preflight needs a total-ink check (e.g. FOGRA39 ≈ 330%).
6. **Open packaging/licensing items:** LittleCMS must be bundled for Windows and macOS (it is MIT; we need
   build artefacts). The FOGRA39 test profile from Ubuntu's colord is GPL and must not be shipped; Hammock
   needs redistributable profiles (e.g. ECI/FOGRA profiles, whose terms allow free distribution) — to confirm.

7. **Many printers still ask for PDF/X-1a.** X-1a forbids transparency, so Hammock needs a flattening step
   for that target: glows, shadows and soft-masked art composited into opaque CMYK images or vector pieces
   before writing. Output profiles should offer PDF/X-4 (native) and PDF/X-1a (flattened).

### Not covered yet
PDF/X-1a output (transparency flattening); live (embedded, subset) fonts as an alternative to outlines; imposition onto press sheets (n-up with gutters);
spot UV and white ink (same mechanism as foil); rich black for large areas; total-ink preflight; drop
shadows and bevels (same raster-effect path as the glow).
