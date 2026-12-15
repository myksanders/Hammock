# Phase 0 spikes

Spikes answer one risky question each, fast. Code here may be rough; what matters is the finding,
which is recorded below and in an ADR. Nothing in `spikes/` is shipped.

| Spike | Status | Decision |
|---|---|---|
| [Text layout](#text-layout-spike) | ✅ Done | [ADR 0003](../docs/adr/0003-compose-text-layout.md): Route A (Avalonia text formatter) |
| Print PDF (CMYK, PDF/X-4) | ⏳ Next | — |
| Document model + undo at scale | ⏳ | — |
| Avalonia canvas performance | ⏳ | — |

## Running a spike

```bash
spikes/assets/fonts/fetch-fonts.sh
dotnet run --project spikes/TextLayout -- --route both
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
