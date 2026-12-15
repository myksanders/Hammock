# 0001. Record architecture decisions

- **Status:** Accepted
- **Date:** 2026-12-15

## Context
Hammock is built mostly by Claude Code across many sessions, reviewed by a project lead who is a
designer rather than a programmer. Reasons behind decisions must survive between sessions and people.

## Decision
Every significant technical or product decision is recorded as an ADR in `docs/adr/`.

## Consequences
Any session can learn *why* the code is shaped as it is before changing it. Reversing a decision
requires writing a new ADR, which forces the trade-off to be stated.
