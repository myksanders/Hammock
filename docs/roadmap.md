# Hammock — Roadmap

> Each phase ends with **exit criteria** that must be demonstrably true before the next phase starts.
> "Build it right" means foundations are proven first; it does not mean building everything at once.

## Phase 0 — Risk burn-down (spikes)
Throwaway-quality code allowed *only* here; the goal is to learn and decide.

| Spike | Proves | Exit criteria |
|---|---|---|
| **Text (routes A & B, time-boxed)** | Composed text layout can do the core feature | A rules text with keywords (bold + reminder text), `{R}{2}` symbols inline, shrink-to-fit, and overset detection; rendered identically to screen and PDF. Arabic/Japanese samples noted as pass/fail, not blocking. |
| **Print PDF** | Colour-managed print output is achievable | One card → PDF/X-4 with CMYK vectors, outlined text, a rasterized glow at 300 dpi, bleed + crop marks; **passes Acrobat Preflight PDF/X-4** and a print shop accepts it. |
| **Document model** | Undo and immutable state scale | 1,000 cards, 10,000 random edits, undo all → identical state; edits stay < 16 ms. |
| **Avalonia canvas** | UI performance | Pan/zoom a 300-card grid of live thumbnails smoothly on a mid-range Windows laptop. |

Output: ADRs for stack, units, PDF writer, text architecture.

**Status:** text spike done (ADR 0003, ADR 0006); print PDF spike done (ADR 0007) and passes Acrobat PDF/X-4 Preflight; a real print-shop proof is still worth doing. Document model spike done (ADR 0008): 1,000 cards, 10,000 random edits, undo all and redo all exact; slowest edit 8.6 ms. Canvas spike done (ADR 0009): judged responsive by the lead on a 4K desktop (~59 fps, 1.7% stutters); smoothness is judged by the lead watching, with benchmark numbers kept for tracking. **Phase 0 is complete.** See `spikes/README.md`.

## Phase 1 — Foundation
- Solution structure (layered projects), CI on Windows + macOS, analyzers, CLAUDE.md.
- Document model + transactions + undo/redo.
- Project format v1 (load/save/migrate), schema editor, sets, cards.
- Card grid (sort/filter/bulk edit) + detail form. CSV import/export with column mapping.
- Embedded git: snapshots and history list.
- **Exit**: import the lead's existing Google Sheet (as CSV), edit cards, undo anything, snapshot, reopen.

**Status:** all steps built and merged (`docs/plans/phase-1.md`); the automated exit demo passes on every
platform. The lead's own run on the real sheet is still to come.

## Phase 2 — Templates and rendering
- Scene tree, canvas editor: select/move/scale/rotate, shapes, pen tool, fill/stroke, groups, clipping, layers panel.
- Place PNG/SVG/PSD; art frame crop/pan; effective-ppi readout.
- Bindings (constant / field) and variant rules.
- Display list + Skia backend; per-card render cache; PNG export.
- Golden-image test harness.
- **Exit**: one real card type of the lead's game rebuilt fully in-app and rendered for the whole set.

**Plan:** `docs/plans/phase-2.md`. The lead's decisions: card art is linked from outside the project, not
copied; the frame is designed in Hammock; text frames are plain until Phase 3.

## Phase 3 — Text, the core
- Production text engine from the spike: styles, Text Rules, symbol library, keyword glossary, fitting.
- On-card text editing; overset indicators in grid and canvas.
- Search and find/replace across the set.
- **Exit**: every card in the set renders its rules text correctly with zero manual styling. ✅ Met: the lead
  judged their real set's rules text right (2026-12-22). **Phase 3 is complete.**

**Plan:** `docs/plans/phase-3.md`. The lead's decisions: symbols are written `{Name}` in card data; styling in
card data is real Markdown; reminder text is chosen per keyword; one frame can hold several fields as styled
paragraphs.

## Phase 4 — Print
- Output profiles (size, bleed, safe, DPI, ICC, marks), soft-proofing.
- PDF/X-4 backend; imposition (n-up sheets, gutters); fonts embedded or outlined.
- Preflight panel.
- Playtest builds (tag + export).
- **Exit**: a full set printed by a real print shop and as home print-and-play.

**Status:** everything is built (`docs/plans/phase-4.md`). The exit is under way: the lead prints the [test deck](plans/print-test.md) at home, then a shop's proof.

## Phase 5 — Node graphs
- Graph runtime promoted to user-facing: node editor UI, effect stacks (shadow, glow, bevel, colour), property graphs.
- Friendly forms open as graphs.
- **Exit**: frame-colour and effects logic of the lead's game expressed entirely in graphs.

**Status:** the node editor and the ready-made effects are built (`docs/plans/phase-5.md`), and grew since: [materials](plans/nodes-materials.md) and
[geometry](plans/nodes-geometry.md) in 0.22. Text rules and links to card data stayed friendly forms, without graphs beneath. Next: [shared parts and looks](plans/shared-parts.md),
proposed for 0.25.

## Phase 6 — Set intelligence and collaboration
- Analytics (distributions, histograms, cross-tabs, keyword frequency, targets).
- Card history with visual diff; remote sync; branches.
- Google Sheets two-way sync with review step.
- Art status tracking.
- TTS / digital exports.

**Status:** not started. Cost curves, counts and targets are proposed for 0.26.

## Phase 7 — Special finishes
- Finish layers (foil, spot UV, white ink, emboss) in templates, bindable to data.
- Separations / spot plates in PDF output; printer presets for finishes.
- **Exit**: a print shop accepts a foil + spot UV job from Hammock.

**Status:** foil, gloss and height on cards are built (0.23, `docs/plans/finishes.md`). [Files for the printer](plans/print-files.md) are agreed for 0.24, after card sizes that work (built): four card printers publish what they ask for.

## Phase 8 — 3D finish preview
- Embedded GPU viewer: tilt the card under studio lighting; foil, gloss, emboss rendered physically. *Built with the [finishes plan](plans/finishes.md), before
  Phase 7's plates.*
- **Exit**: the lead judges it production-useful for previewing finishes.

**Status:** built in 0.23. The lead's judgement is still to come.

## Phase 9 — Ready for others
- Onboarding (`docs/plans/first-run.md`), sample projects. (The guide is in the app already: ADR 0053.)
- UI localization, translatable card fields, per-language output.
- Code signing (Windows), notarization (macOS). (Installers and in-app updates came early, at the lead's request: ADR 0024.)
- Role-based workspaces (Designer / Artist / Production).

**Status:** the first run and the example game are built (0.21). The rest is not started.
