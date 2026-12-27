# 0064. A card in 3D without a 3D engine: one shader in Skia

- **Status:** Accepted
- **Date:** 2026-12-27

## Context
Part 3 of the [finishes plan](../plans/finishes.md): a window with the current card to turn in the hand, under lights that make its foil, gloss and height show, and pictures of that to
save. Architecture §7a thought of an OpenGL or Vulkan surface. That means separate graphics code for each system, or an engine far larger than Hammock.

## Decision
- **One shader draws the card, in the graphics library the canvas uses** (`Hammock.Rendering/Space`). A card is a slab with round corners. For every pixel the
  shader finds where the line of sight meets it, looks up the ink and finishes there, and lights them. There is no mesh, no new dependency, and
  Skia translates it for Direct3D, Metal and OpenGL.
- **It also draws without a graphics card**, on the processor, in the same picture. So pictures are tested as every other drawing is, with golden images.
- **The slab is found by its distance**, halving the stretch where the line of sight can meet it. So the card is solid and as thick as the project says from every side, exactly from its edge too.
- **The card is `CardFace`**: the maps the export writes (ADR 0063), as pictures a graphics card can take. What the window shows is what goes to Blender.
- **The lights are rectangles with soft sides**, and foil and varnish mirror them, by formula and without random samples. So a frame is final when it is drawn,
  nothing flickers while the card moves, and a saved picture is the picture seen. Three rooms are chosen by eye (`CardLights`): a studio, daylight from a window, a lamp over a table.
- **Paper's relief is lit as if it were steeper, and hollows get less light.** Paper facing its light hardly changes with a slope: a raised shell looked printed.
- **Holographic foil takes its colours from the angle** between the eye, the light and each facet, so they run as the card turns.
- **Maps come in steps**: a rough one at once, a finer one when it is ready, from the background. While someone types, the card in the window follows.
- **How the card moves is a class without a window** (`CardMotion`): it follows the pointer with a little weight, glides, and sways when left alone. Dragging down has the face look down,
  as if it were held by its front. The lead asked for that after trying the opposite. A preference turns it round, as 3D programs differ.
- **Saved pictures are drawn in tiles, a few each frame**, on the window's own graphics card, so 4K doesn't stop the window. If it makes no progress, the processor takes over.
- **Turning cards are GIFs or numbered pictures, written by Hammock.** A GIF is a small open format, and its writer (`GifWriter`, in Imaging) can do what this needs: colours
  chosen for each picture and mixed from two where they fall short, and only what changed stored. Video needs an encoder, and the good ones have licences or
  patents that don't fit ADR 0004. Every video program reads numbered pictures.
- **Both movements end where they began** (`CardLoop`), so a loop has no seam.
- **A GIF always has the scene behind the card.** It knows only see-through or not, and a soft shadow or a smooth edge would turn ragged. PNG pictures can be see-through.

## Checked
The lead's computer (Windows, Radeon RX 9070 XT) drew the test in under 5 ms at every size up to 2,400 × 2,400, at a steady 60 pictures a second. Mesa's OpenGL on processor cores takes
17 ms at 800 × 800. CI drew the finished shaders on Windows (Direct3D, on a processor) and on a Mac (Metal). On all three systems the picture is the processor's, to a tenth of a step in 255.

## Consequences
- It draws one card. Boxes, decks and scenes go to a 3D program through the export.
- The card doesn't mirror itself or cast shadows on itself: a raised letter has a lit and a dark side and dimmer hollows, but throws no shadow over the paper beside it.
- Without a graphics card, the window draws small while the card moves and in full once it is let go. It says so.
- The rooms and the strength of the relief are judged by eye. A change to them changes golden images and needs the lead to look.
