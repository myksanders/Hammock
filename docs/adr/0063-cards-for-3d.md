# 0063. Cards for 3D: maps and glTF, written by Hammock

- **Status:** Accepted
- **Date:** 2026-12-27

## Context
Part 2 of the [finishes plan](../plans/finishes.md): cards go to Blender and other 3D programs with their foil, gloss and height, as an object to render at once and as
pictures to build a material from. The [3D window](../plans/finishes.md#3-the-3d-window) will draw from the same pictures.

## Decision
- **`CardMaps` is one side of a card as a material**: its ink, foil, gloss and height at one resolution, cut to the card, on the pixels a PNG export without bleed has. Every other map
  follows from these when asked for. It lives in Rendering, for the export and the 3D window alike.
- **Ink over foil is the tint of the metal**: the base colour is the ink multiplied by the foil's colour, by as much as it is foil. Nothing is lit in it.
- **Heights are drawn in half floats, all the way.** Their slopes get lit, and 256 steps show as terraces. Skia works in bytes in two places whatever it is given: temporary
  layers and blurs on the processor. So when sources ask for it (`IRenderSources.InHalfFloats`) `FinishPictures` lays its layers itself and
  blurs are done in C# (`FineBlur`). Nothing else asks, so every other drawing is as it was, to the pixel. It costs memory, about 2 GB for the hardest recipe card at 1,200 ppi,
  so that is the most this export takes.
- **Normals follow from the height at its real size**, not from a strength someone has to guess: 0.3 mm of rise over so many millimetres is a slope.
- **glTF 2.0, in one `.glb` a card, written by Hammock** (`GlbFile`), in a project of its own, `Hammock.Gltf`, on Rendering as `Hammock.Print` is: Rendering draws and knows no
  file formats with JSON in them. It is a small, open format: some JSON and the pictures. Gloss is its clear coat extension, with the relief's normals
  again, as varnish follows an emboss but lies smooth over holographic facets. The card is in metres at its real size, stands upright and faces +Z.
- **A card is strips, not a fan** (`CardSolid`): the front and back are cut from the top down, so the mesh can be cut further and bent.
- **Holographic foil is metal whose facets lean and have colours of their own**, from `FoilFacets`, the pattern the canvas shows. glTF has an extension for iridescence, but on metal it hardly
  shows. In the object the rainbow is in the base colour, ready to render. In the maps it is a picture of its own, `FoilPattern`: whoever builds a material wants the ink clean.
- **Files are named with the words 3D programs look for** (`Goblin_Front_BaseColor.png`), in English whatever Hammock's language. Blender's Node Wrangler
  then connects them by itself. Gloss is called `Clearcoat`, as a file called `Gloss` would be taken for the opposite of roughness.
- **Every card gets the same files**, even all black ones, so one material serves a set.
- **How round and how thick cards are belongs to the project** (`ProjectFinishes.Corners`, `Thickness`), beside its foil, in format 20, which no release has written yet.
- `CardBatch` goes through cards for the PNG export and this one: one at a time, sharing the pictures they have in common.

## Checked
Unit tests: the colours are those of a PNG export pixel for pixel, normals are the slopes of the 16-bit height, the solid is closed and faces outwards. By hand, with tools that aren't
shipped: the Khronos glTF validator finds no errors or warnings, and in Blender 5.3 the card has its real size, a raised disc is brightest on the side
a lamp stands, from four sides, on the front and on the back, and Node Wrangler's own matching puts every map in its place.

## Consequences
- glTF viewers without the clear coat extension show gloss as plain paper.
- The rainbow of holographic foil doesn't move with the light in an exported object. The guide says so, and how to build one that does.
- Two maps from two resolutions don't line up; a set is exported at one.
