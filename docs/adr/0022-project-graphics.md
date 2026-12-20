# 0022. Project graphics: assets kept in the project, pictures read by Hammock.Imaging, SVG as layers

- **Status:** Accepted
- **Date:** 2026-12-20

## Context
Step 6 of Phase 2 brings the lead's own graphics into templates: frame pieces, icons, cost symbols and
textures (card art is step 7 and stays linked, decision E). Decision H keeps these graphics in the project and
in its snapshots. The lead works in Adobe's apps, so the files are PNG, JPEG, TIFF (often CMYK), Photoshop
files and SVG from Illustrator. ADR 0004 allows only permissive licences. Pictures can be large (a 300 ppi
frame), and the canvas must stay smooth while they load.

## Decision
**Assets are copied into the project.** Placing a picture copies it into `assets/`
(`ProjectFormat.AssetsFolder`), and the picture layer names it by its file name there.
- A file whose bytes are already in `assets/` isn't copied again; a different file with the same name gets
  a number (`emblem (2).png`). Copies are written to a `.partial` file and then moved, so a half-written file
  is never seen. Assets are never rewritten.
- Hammock reads the file before copying it, so a damaged file is refused and never copied in.
- Nothing in the model changes: picture layers already held a file name. The project format stays 4.

**Snapshots keep the project's own files.** `assets/` and `fonts/` (`ProjectFormat.OwnFileFolders`) are
committed byte for byte beside the model's files and written back when a snapshot is restored. This closes
ADR 0021's open point. Hidden system files and `.partial` files are left out.

**Pictures are read by a layer of their own.** `Hammock.Imaging` (on Model and Rendering, using SkiaSharp
and LibTiff.NET) turns a file into an `SKImage`. The App uses it; Services may not, so the App inspects a
picture and passes its size to Services.
- **PNG, JPEG and WebP:** SkiaSharp, which also turns photos upright from their EXIF orientation. Hammock reads
  the resolution itself: PNG's `pHYs` chunk, then JPEG's JFIF header or EXIF resolution.
- **TIFF:** **LibTiff.NET** 2.4 (BitMiracle; BSD-style licence covering its LibTIFF, IJG and zlib parts; no
  native code, no other packages). Its own reader handles every compression and colour kind except CMYK
  above 8 bits, so Hammock reads CMYK itself: 8 or 16 bits, in strips or tiles, interleaved or in planes,
  with or without transparency.
- **Photoshop (PSD and PSB):** Hammock's own reader of the **flattened picture** that Photoshop saves with
  "Maximize Compatibility". Bitmap, grey, duotone (as grey), indexed, RGB and CMYK, at 1, 8, 16 and 32 bits,
  raw or RLE-compressed. Transparency is kept and Photoshop's white matte removed. Layers aren't read.
- **CMYK** pictures are shown with the same simple formula as CMYK colours until colour management (ADR
  0007), so they are close, not exact.
- A picture that doesn't state its resolution is taken as 300 ppi. A picture prints at its own size
  (pixels ÷ ppi).

**Decoding for the screen.** `PictureCache` (App) decodes on background threads at the size the screen needs:
the longer side of its box on the card at 600 ppi (sharp when zoomed in on a high-density display), rounded
up to a power of two between 64 and 4096 pixels, so resizing a picture doesn't re-read the file every step. Finished pictures reach the render thread as an
immutable set (`CardSources`), never the cache itself. `AssetsWatcher` watches `assets/` and re-reads a
picture 300 ms after it changes; a picture that is gone shows a placeholder with a dashed caution outline.

**SVG becomes editable layers.** Hammock's own importer (`Hammock.Services/Graphics/Svg`) turns an SVG into
a group of shapes, so the drawing is edited in Hammock, not linked. SVG files are not copied into `assets/`.
- Paths, rectangles, circles, ellipses, lines, polylines and polygons; groups; `use` and `symbol`;
  transforms; fills, outlines and dashes; linear and radial gradients; clip paths become clipping masks;
  opacity; CSS in `<style>` and `style` attributes.
- Rectangles and ellipses stay rectangle and ellipse layers when they aren't skewed; everything else
  becomes paths.
- Layer names come from Inkscape labels, Illustrator's `data-name` or the element's id.
- **Sizes:** a file from Illustrator (its "Generator: Adobe Illustrator" comment) uses 1 unit = 1 pt, as
  Illustrator means it; other files follow CSS (1 px = 0.75 pt) or their own units.
- Text, embedded pictures, masks, filters and patterns are left out, and Hammock says which and how many.
- The XML reader resolves no external files and limits entity expansion.

## Alternatives considered
- **Magick.NET** reads nearly everything, including PSD layers, and was tried first. Its native library
  bundles LGPL code (glib, pango, cairo, librsvg and others; see its `Notice.txt`), which ADR 0004 doesn't
  allow. Rejected.
- **Svg.Skia** draws SVG but needs SkiaSharp 4 (ADR 0006 pins 3.x), and its `Svg.Custom` model is MS-PL. It
  would also give a picture, not editable layers. Rejected.
- **A TIFF reader of our own:** TIFF's many compressions make that a large job; LibTiff.NET is mature and
  permissive.

## Consequences
- Licences: `licenses/libtiff-net.txt` ships with the app. Architecture tests let only `Hammock.Imaging` use
  LibTiff.NET.
- **Known limits:**
  - Photoshop files saved without "Maximize Compatibility" have no flattened picture; Hammock says it can't
    read them.
  - TIFF and Photoshop pictures are decoded whole before being shrunk, so a very large file takes longer.
  - TIFF orientations other than upright aren't turned.
  - An SVG shape whose fill and outline have different opacities uses the fill's.
  - A radial gradient under uneven scaling in SVG is approximated.
  - A picture shows its placeholder for a moment while it loads.
- Phase 4's colour management replaces the simple CMYK formula for pictures as well as colours.
- Step 7's card art reuses `Hammock.Imaging` and the cache, with its files outside the project.
