# 0004. Free with donations; permissive dependencies only

- **Status:** Accepted (Hammock's own licence still to be chosen)
- **Date:** 2026-12-15

## Context
Hammock starts as a personal tool and is meant to be shared widely with card game makers, for free,
supported by donations.

## Decision
- Hammock is distributed free of charge; donations are welcome.
- Only permissively licensed dependencies (MIT, Apache-2.0, BSD, zlib and similar) are allowed, so any
  future licence for Hammock (open source or not) stays possible.

## Amendment (2026-12-19, approved by the lead)
A library under a copyleft licence **with a linking exception** may be used if Hammock ships it unmodified.
The exception must free the combined program from the licence's terms, as libgit2's GPLv2 linking
exception does. Its licence text ships with the app. The first such library is libgit2, through
LibGit2Sharp (ADR 0015). Each further case is still checked before it is added.

## Clarification (2026-12-19): fonts
Fonts under the **SIL Open Font License 1.1** count as permissive here. The OFL lets a font be bundled with
any software, free or sold. It forbids only selling the font on its own, and requires a changed font to be
renamed. Hammock ships its fonts unchanged, with their licence (ADR 0016).

## Consequences
- Every new dependency's licence is checked before it is added.
- Open: whether Hammock's own source is open (e.g. MIT, MPL-2.0, GPL-3.0) or closed. Decide before public release.
