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

## Consequences
- Every new dependency's licence is checked before it is added.
- Open: whether Hammock's own source is open (e.g. MIT, MPL-2.0, GPL-3.0) or closed. Decide before public release.
