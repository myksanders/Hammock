# 0010. One project per layer, with the dependency rules checked by tests

- **Status:** Accepted
- **Date:** 2026-12-19

## Context
Architecture §2 layers Hammock so that the hard logic never depends on the UI and can be tested
headlessly. Layering only by convention erodes: one convenient shortcut at a time. The first draft of
the diagram also placed Persistence *below* the document model, but persistence reads and writes model
types, so it must depend on the model, not the other way round.

## Decision
- Production code lives in `src/`, one .NET project (assembly) per layer:
  `Hammock.Model` ← `Hammock.Persistence` ← `Hammock.Services` ← `Hammock.App`.
  Text, Graph, Colour and Evaluation projects are added when their phases start, not as empty shells.
- **Model** is pure .NET: no UI, graphics, file-format or git libraries.
- **Persistence** sits *above* the model (correcting the first diagram).
- **App** uses Services and Model only. It never reads or writes project files itself.
- `tests/Hammock.Architecture.Tests` enforces this. It checks each project file's references and
  packages, and the assemblies each compiled layer actually uses. That second check catches a layer using
  one it can only reach indirectly. Every project in `src/` must be listed in the rules.
- User-visible text lives in `Hammock.App/Resources/Strings.resx`; a test refuses hard-coded text in `.axaml` files.
- Production code never references `spikes/`.

## Amendment (2026-12-20, ADR 0018)
Two layers joined in Phase 2: `Hammock.Evaluation` (on Model; no graphics libraries) and
`Hammock.Rendering` (on Evaluation and SkiaSharp). Both sit below Services; the rules list them.

## Consequences
- A wrong-direction dependency fails CI with a message naming the offending layer.
- Adding a layer or a package to a layer is a deliberate edit to the rules, visible in review.
- Translating the app means adding `Strings.<language>.resx` files; no code changes.
