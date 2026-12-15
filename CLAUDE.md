# Working on Hammock

Read `docs/vision.md`, `docs/architecture.md`, `docs/roadmap.md` and the ADRs in `docs/adr/` before
making design decisions.

## Principles
- Build it right, not fast: no shortcuts taken only because they are convenient.
- Respect the layering in `docs/architecture.md` §2: dependencies point downward; no logic in the UI layer.
- Every document change goes through a transaction so it is undoable.
- Physical units in the model, never pixels.
- Only permissively licensed dependencies (ADR 0004).
- Significant decisions get an ADR.

## The project lead
A graphic designer (Adobe, 2D/3D/motion) with some IT, Python, bash and SQL background, new to git.
Explain changes in plain language, and say what to check visually.

## Data
Real card data (CSV exports of the lead's Google Sheet) is private and must never be committed.
Keep it in `private/`, which is git-ignored.
