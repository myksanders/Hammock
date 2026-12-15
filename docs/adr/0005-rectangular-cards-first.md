# 0005. Rectangular cards only, until the core is excellent

- **Status:** Accepted
- **Date:** 2026-12-15

## Context
Many card-making tools exist. Hammock's goal is to serve one niche better than all of them, with a
clean, focused UI. Breadth too early dilutes that.

## Decision
Support rectangular cards at standard sizes (poker, bridge, tarot, mini, square) and custom rectangular
sizes. Non-rectangular shapes and die-cuts are out of scope until the core is excellent.
Double-sided cards and card backs come later, but the model must not prevent them.

## Consequences
Simpler layout, imposition and preflight. The card model keeps a "faces" concept so backs fit later
without a format break.
