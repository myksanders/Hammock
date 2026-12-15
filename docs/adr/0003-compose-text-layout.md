# 0003. Compose text layout from proven parts

- **Status:** Proposed — to be accepted or revised after the Phase 0 text spike
- **Date:** 2026-12-15

## Context
Smart rules text (keyword styling, inline symbols, fitting, overset detection) is Hammock's most
important feature. Writing a general-purpose text engine is a well-known effort sink. But card text is
a small subset of typesetting: one box, a few paragraphs, no pagination or text threading.

## Decision
Do not write a text engine from scratch. Use HarfBuzz for shaping and existing permissive
implementations for Unicode line breaking and bidi. Write only the card-specific layers: Text Rules,
inline symbols, line filling, shrink-to-fit and overset.

Phase 0 compares, on the same test cards, in a fixed time box:
- **A:** Avalonia's text formatter with custom inline runs, converted to Hammock's display list.
- **B:** a thin layout layer of our own over HarfBuzz + reused Unicode algorithms.

## Consequences
- The hard 80% (shaping, Unicode algorithms) comes from mature projects.
- Text Rules are ours either way; no library offers them.
- If neither route meets the bar within the time box, stop and revisit (including ADR 0002's fallback).
