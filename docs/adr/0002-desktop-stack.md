# 0002. C# / .NET 10, Avalonia, SkiaSharp

- **Status:** Accepted
- **Date:** 2026-12-15

## Context
Hammock is a graphics-heavy desktop app for Windows first, then macOS. It must stay maintainable for
years, and most code will be written by an AI and reviewed by a non-specialist, so the compiler should
catch as many mistakes as possible. Considered: C++/Qt, Tauri/Electron + TypeScript, Rust (egui/iced).

## Decision
- C# on .NET 10 (LTS), nullable reference types on, warnings as errors.
- Avalonia for the UI (MVVM, custom-drawn canvas and node editor).
- SkiaSharp for screen and raster rendering; HarfBuzzSharp for text shaping.
- LittleCMS for colour management; a PDF/X-4 backend over Hammock's display list (writer choice in Phase 0).

## Consequences
- One codebase for Windows and macOS; strong typing and tooling.
- Skia's PDF output is RGB-only, so print PDF needs its own backend.
- C++/Qt was the runner-up (best-in-class text) and is the fallback if Phase 0 spikes fail.
