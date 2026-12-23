# Phase 0 spikes

Spikes answer one risky question each, fast. Code here may be rough; what matters is the finding,
which is recorded below and in an ADR. Nothing in `spikes/` is shipped.

| Spike | Status | Decision |
|---|---|---|
| [Text layout](#text-layout-spike) | ✅ Done | [ADR 0003](../docs/adr/0003-compose-text-layout.md): Route A (Avalonia text formatter) |
| [Print PDF](#print-pdf-spike) (CMYK, PDF/X-4) | ✅ Done — passes Acrobat Preflight PDF/X-4 | [ADR 0007](../docs/adr/0007-own-print-pdf-writer.md): Hammock's own PDF/X-4 writer + LittleCMS |
| [Document model + undo at scale](#document-model-spike) | ✅ Done | [ADR 0008](../docs/adr/0008-immutable-document-and-undo.md): immutable project tree, undo restores versions |
| [Look graph](#look-graph-spike) (per-card effects, Phase 5) | ✅ Done | Phase 5 step 1's ADR: SkSL and baked noise for the heavy nodes, built-in filters for the light ones, a per-layer cache |
| [Canvas performance](#canvas-spike) (300 live thumbnails) | ✅ Done — judged good enough by the project lead, watching it run | [ADR 0009](../docs/adr/0009-canvas-draws-cached-thumbnails.md): cached multi-resolution thumbnails |

## Running a spike

```bash
spikes/assets/fonts/fetch-fonts.sh
dotnet run --project spikes/TextLayout -- --route both
dotnet run --project spikes/PrintPdf                     # Linux: needs liblcms2-2 and colord-data
python3 -I spikes/PrintPdf/verify/plates.py spikes/out/print/single-card.pdf spikes/out/print/plates
dotnet run --project spikes/DocumentModel -c Release   # options: --cards 1000 --edits 10000 --seed 7
dotnet run --project spikes/Canvas -c Release -- --render software --cores 4 --exit   # opens a window
dotnet run --project spikes/LookGraph -c Release        # --quick: 60 cards instead of 300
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

## Document model spike

**Question:** can "the project is one immutable tree, undo restores the previous version" carry a
real set — 1,000 cards, 10,000 edits — fast enough to feel instant, and restore everything exactly?

**What it does:** builds a project (schema, 1,000 cards, a template with nested layer groups) and makes
10,000 random edits: text, numbers, choices, renames, bulk edits of 50 cards, adding, duplicating and
deleting cards, adding and reordering schema fields, nudging, hiding and regrouping layers, 60-frame
drags (one undo step each) and cancelled drags — with undo and redo mixed in at random. After every step
it fingerprints the whole project's content (SHA-256) and checks undo and redo against an independent
record. Then it undoes everything, checks it is back at the start, redoes everything, and checks it is
back at the end. A background thread reads the project the whole time with no locks, like a renderer.

**Result** (1,000 cards, 10,000 edits, Linux container): **all checks passed.**

| Measure | Median | 99th percentile | Worst |
|---|---|---|---|
| Edit, including change detection | 0.24 ms | 1.1 ms | 8.6 ms (target < 16 ms) |
| Drag frame | 0.001 ms | 0.007 ms | 2.1 ms |
| Undo | 0.25 ms | 1.1 ms | 4.3 ms |

- History of 8,690 undo steps: 15.7 MB, about 1.8 KB per step. Undo all took about 1 s.
- 864,000 lock-free reads by the background thread, none inconsistent.
- **The test catches broken undo:** with undo deliberately sabotaged (1 in 50 undos does nothing),
  the run fails and exits non-zero.
- Headroom, 10,000 cards × 3,000 edits: median edit 2.3 ms, 99th percentile 6.6 ms, worst 25 ms; all
  checks pass.

### Findings
1. **Undo by keeping versions works** and is correct by construction: features never write undo code.
   See ADR 0008.
2. **Change detection must come from the edit**, not from comparing the whole project afterwards. The
   spike compares every card, which is why edits cost ~2 ms at 10,000 cards. The production document
   records which cards, fields and layers a transaction touched.
3. **Snapshots are naturally thread-safe**, so background rendering and export need no locking.
4. **Undo stays exact even if something goes wrong mid-history**, because each step restores a stored
   version rather than replaying changes.

### Not covered yet
Saving and reopening (file format, snapshots, version history), merging changes from Google Sheets,
history limits for very long sessions, and selection/view state (which is deliberately *not* undoable
project data).

## Canvas spike

**Question:** can Hammock's canvas pan and zoom a grid of 300 live card thumbnails smoothly on a
mid-range Windows laptop, while cards are being edited?

**How it is tested:** the benchmark app (`spikes/Canvas`) opens a window and plays a fixed 31-second
script. It shows all 300 cards, zooms in to three cards across, tours the set close up, zooms in and out
fast between the whole set and one card, then shows one card filling the window. A card on screen is
edited every 0.2 s throughout. Every frame is timed on the render thread. A frame over 25 ms is a
visible stutter. **Smooth = at most 1% of frames stutter overall and 3% in any phase.** The report
also records how long edits take to appear, and how often a lower-resolution stand-in was shown.

Since no mid-range laptop is to hand, the same test is run in steps from easy to harsh:

| Where | Drawing | Result |
|---|---|---|
| Lead's PC (Core Ultra 7 270K, RTX 5070 Ti), 4K | graphics card | Round 1: 27–68% stutters per phase. **Round 2: ~59 fps, 1.7% stutters overall** (0–6% per phase) |
| Lead's PC, 4K, old 28 MB graphics memory setting | graphics card | Round 2 check: 53% stutters in the overview (0.2% with the fix) — **cause confirmed** |
| Lead's PC, 2854 × 1448 window | graphics card (the integrated-graphics switch did not apply) | Round 2: ~59 fps, 1.1% stutters overall |
| Lead's PC, 2854 × 1448 window | software only, 4 threads | Round 2: 48–58 fps, 11% stutters (beyond the target: no laptop draws without graphics) |
| GitHub Windows machine (CI), 4 threads, no graphics card, 1024 × 697 window | software only | 🟡 Varies: one run smooth (0.4% stutters), a later one not (2.0%). ~62 fps either way |
| This Linux container, 2 threads, virtual display 1440 × 756 | software only | ✅ Smooth: 61 fps, 0.1% stutters |

CI builds a ready-to-run Windows package (`HammockCanvasBenchmark-windows` artifact) with three
double-click launchers and a README for these runs. It also runs the benchmark on every push.

**GitHub Windows machine, in detail:** drawing all 300 cards takes 2.7 ms of a 16.7 ms frame; all 300
thumbnails are ready 1.8 s after opening; an edited card shows its change after 18 ms typically, 34 ms
at worst.

### Findings so far
1. **Cached thumbnails at several resolutions make movement independent of card complexity.** Drawing
   300 cards from images costs ~3 ms per frame even without a graphics card. See ADR 0009.
2. **Route A text layout works on background threads** (hundreds of layouts across worker threads, no
   errors), so the chosen text route does not tie layout to the UI thread.
3. **Edits must jump the queue.** Without priority, an edited card waited behind every newly visible
   thumbnail during fast movement; with it, the change shows within 2–3 frames.
4. **Background work scheduling is easy to get subtly wrong.** The first version could lose a request
   when two workers raced for it, leaving cards blank until the next wake-up. Production code uses a proper
   work queue, and its tests cover this.
5. **Memory:** about 430 MB of thumbnails after the zoom-heavy run. Production needs a budget suited to
   the machine, and should count graphics-card memory too.
6. **Stutters are not in the card drawing.** In the CI run that failed (2.0% stutters), drawing 300 cards
   still took ~2.5 ms. The stutters were single missed refreshes (~31 ms frames), so the time went elsewhere:
   presenting the frame without a graphics card, or other load on GitHub's shared machine. Next step if
   this matters on real machines: measure the whole frame (UI thread, composition, presenting), not just drawing.
7. **Window size matters for software drawing.** The CI window is small, so the lead's full-screen runs
   are the real test.
8. **One CI run hung** until GitHub cancelled it, with no log. It did not happen again in later runs, and
   could not be reproduced in the container. The benchmark now writes a progress log, has a stall watchdog
   (no frame for 30 s: save a partial report and quit), and CI caps the run at 6 minutes, so any repeat
   shows exactly where it stopped. If it recurs, it is a finding about the canvas, not just CI.

### Round 1 on the lead's PC, and what changed
All three runs on a fast desktop with a 4K screen were not smooth, which exposed three real problems:

1. **Avalonia lets Skia keep only 28 MB of images on the graphics card** (`SkiaOptions.MaxGpuResourceSizeBytes`
   default). The 4K overview needs ~110 MB of thumbnails, so images were most likely evicted and re-uploaded every
   frame. That would explain why an RTX 5070 stuttered, and why "integrated graphics" looked the same.
   Now 512 MB; launcher 4 re-runs with the old setting to confirm the cause. The production canvas sets this
   deliberately, sized to the thumbnail budget.
2. **Blank cards (up to 57% while panning close up).** Eviction protected only the smallest size, but at 4K the
   overview uses a larger one, so cards lost every image. Now the two smallest sizes (64 and 128 px) are kept
   for every card at all times, rendered at start-up (they are small: ~0.1 MB per card).
3. **Huge thumbnails** (2,048 px, 23 MB each, 57–67 ms to make) for close-ups on a 4K screen. With a graphics
   card, cards wider than 1,024 px on screen are now drawn straight from their vectors. Without one, vectors cost
   ~15 ms per large card per frame (measured), so software drawing still uses the big image.

Also: the report now names the graphics chip (to check the integrated-graphics switch), and runs 2 and 3 use a
1920 × 1080 window, since a laptop drives its own screen, not a 4K monitor.

**Software drawing at 4K is out of scope:** even showing only small images, the processor must fill 8 million
pixels per frame (~18 fps in the container). No laptop draws a 4K screen without graphics.

### Round 2 on the lead's PC, and the verdict
- **The graphics memory setting was the main cause.** Same PC, same run: Avalonia's 28 MB default gives 53%
  stutters in the overview; 512 MB gives 0.2%.
- **No card was ever blank**, and edits showed within ~20–30 ms typically, 58 ms at worst.
- **The remaining hitches are while zooming** (zoom-in 6%, fast zoom 3.4% on the RTX run), when new
  thumbnail sizes are uploaded to the graphics card mid-frame (draw time 99th percentile 14–26 ms). A
  per-frame upload limit should smooth this; it is a polish item for the production canvas, not a risk.
- **Two test-harness shortcomings, not app problems:** the integrated-graphics switch did not take effect
  (ANGLE still chose the RTX), and the "laptop-sized" 1920 × 1080 window opened at 2854 × 1448 at 200%
  display scaling (setting the size on open was ignored). Neither changes the verdict.

**Verdict (project lead, 2026-12-16):** having watched all four runs, the lead judged the responsiveness
good: cards loaded and stayed loaded, and the few hitches still "made sense" as motion. Buttery smooth is the
goal, but designing around an extreme case would be too narrow. The 1%-stutter bar was Claude's own, stricter
than the roadmap's "smoothly"; from here, **smoothness is judged by the lead watching the app on
representative hardware**, and the benchmark numbers are kept to track regressions and improvements.

### Not covered yet
Selection, hover and handles on top of the grid; a per-frame limit on uploads to the graphics card;
grids larger than 300 cards; macOS (the app runs there, but it has not been measured).

## Look graph spike

**Question (Phase 5, step 0):** can a look worked out per card from a graph of small operations keep up on the CPU,
on the canvas, in a 300-card gallery and at 300 ppi for print, and stay the same look at every resolution?

**Setup:** one poker card in points with a look built from Skia's building blocks: a drop shadow on the name
(alpha → offset → blur → colour → behind), a lit bevel on the frame, wear from noise seeded per card, and the art
through a gradient map written in SkSL, fed by the art drawn to an offscreen image. Every size is in points, so the
same look is drawn at any resolution. Two engines for the heavy parts: Skia's built-in filters (lighting, Perlin
noise), and SkSL with a noise tile baked once. Measured on 4 cores (Ubuntu, x64, CPU drawing as thumbnails and
print do today); CI runs it on Linux and Windows.

**Findings** (300 cards):

| | Built-in filters | SkSL + baked noise |
|---|---|---|
| Canvas, whole card redrawn (290 ppi) | 1,084 ms | 276 ms |
| … with a per-layer cache, the shadow's slider moving | | **8.4 ms** (slowest 11.9) |
| Bevel alone | ≈ 650 ms | ≈ 86 ms |
| Gallery, 300 thumbnails, 4 cores | 17.1 s | 4.3 s |
| Print, one card at 300 ppi | 1.29 s | 0.30 s |
| Resolution: 300 ppi scaled down vs drawn at 75 ppi (mean difference, 0–255) | 2.2 | 1.7 (the plain card alone: 1.1–1.5) |
| Same card drawn twice | identical | identical |

- **Every operation follows the canvas's scale**, built-in filters and SkSL alike: sizes in mm and points give the
  same look at every resolution, within antialiasing.
- **Skia's lighting and Perlin noise are too slow on the CPU** for live work (a bevel: 650 ms at canvas size). The
  same bevel in a few lines of SkSL (light from four samples of the blurred alpha) costs 86 ms and looks the same;
  noise baked once into a seamless tile, shifted and turned by each card's seed, is far cheaper than computing it.
- **Blur, offset, colour and blending are cheap** as built-in filters (a drop shadow: about 2 ms).
- **No look redraws a whole card at 60 frames a second on the CPU**, but it doesn't need to: with each layer's result
  kept, moving a slider redraws one layer in 8 ms.
- **SkSL needs its input as an image**: SkiaSharp doesn't expose a runtime shader as an image filter, so a layer is
  drawn offscreen first. It works and its cost is included above. (SkSL also reserves GLSL's built-in names: a
  uniform called `step` doesn't compile.)
- The graphics card wasn't measured; these CPU numbers are the floor.

**Decision:** heavy nodes (light, noise, anything per-pixel and custom) are written in SkSL, noise comes from baked
seamless tiles, light nodes use Skia's built-in filters, and the canvas keeps each layer's evaluated look, redrawing
only the layers whose graph or inputs changed. Recorded in the ADR of Phase 5 step 1.

