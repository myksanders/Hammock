# 0011. Lengths are whole numbers of EMUs

- **Status:** Accepted
- **Date:** 2026-12-19

## Context
Hammock stores physical sizes (cards, bleed, margins, strokes, effects), never pixels (vision §2).
Designers work in millimetres, inches and points interchangeably. Architecture §3 leaned towards
"points in a `double`", but binary floating point cannot hold most decimal values exactly:
1 mm converted to inches and back is 0.9999999999999999 mm. The consequences are real:
- a 63 × 88 mm card fails an equality check against a preset;
- saved files carry noise like `62.99999999999999`, cluttering snapshot diffs;
- hashes disagree for "the same" length.

## Decision
- `Hammock.Model.Units.Length` stores a 64-bit whole number of **EMUs** (English Metric Units, from Office
  Open XML): 1 mm = 36,000; 1 cm = 360,000; 1 pt = 12,700; 1 pc = 152,400; 1 in = 914,400. Every unit a
  designer uses is a whole number of EMUs, so conversions between them are exact.
- Resolution is about 0.03 µm, far below anything printable (a 2,400 dpi dot is ~10.6 µm).
  Range is about ±250,000 km.
- **Arithmetic:** adding and subtracting are exact. Scaling by a number rounds to the nearest EMU.
  Overflow throws rather than wrapping.
- **Creating lengths:** from whole numbers (always exact), from `decimal` (exact for ordinary values), or
  from `double` (for results of calculations).
- **Renderers** ask for `.Points` or `.Millimetres` as a `double` at the last moment.
- **Text:** `LengthText` parses what designers type ("63 mm", "2,5 mm" in German, "1\"", "72pt"), refuses
  pixels and thousands separators, and formats for display per culture. `FormatExact` writes millimetres
  with up to 6 decimals, which always parses back to the identical EMU (checked on 100,000 random values).
- `PhysicalSize` holds a positive width and height, with common card presets (63 × 88 mm and others).

## Consequences
- Equality, hashing and file round-trips are exact.
- Files store lengths as readable millimetre text (e.g. `"63mm"`); details in the project format ADR (0012).
- A length can't express "pixels"; pixel sizes exist only inside render backends at a chosen DPI.
- Code that needs a fraction of a length (e.g. ⅓ of a card) gets the nearest EMU, never a drifting double.
