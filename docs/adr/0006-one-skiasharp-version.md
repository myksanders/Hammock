# 0006. One SkiaSharp version, set by Avalonia

- **Status:** Accepted
- **Date:** 2026-12-15

## Context
A .NET process can load only one version of SkiaSharp. Avalonia 12.2 is built on SkiaSharp 3.119,
while the newest releases of related packages (SkiaSharp.HarfBuzz, Svg.Skia, RichTextKit) target
SkiaSharp 4.x. Mixing them compiles but fails or misbehaves at run time.

## Decision
SkiaSharp, HarfBuzzSharp and every Skia-based package use the versions Avalonia uses. All versions are
pinned in `Directory.Packages.props`. Today: Avalonia 12.2.1, SkiaSharp 3.119.4, HarfBuzzSharp 8.3.1.5,
Svg.Skia 5.1.1.

## Consequences
- Upgrading Skia means upgrading Avalonia first, as one deliberate change with golden-image tests run.
- Some newer package features stay unavailable until Avalonia moves to SkiaSharp 4.
