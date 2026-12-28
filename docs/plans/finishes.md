# Finishes: real foil masks, cards for 3D, and a card you can tilt

> Status: **parts 1 to 3 built**, 2026-12-27; part 4 is now planned in [Ready to print](print-files.md). The lead asked for this plan, starting with export for 3D renders and with the 3D window in it.
> Built after the two node batches (materials and geometry), whose nodes draw the masks. It takes roadmap Phases 7 and 8 and
> puts the part that needs no printer first.

![One card tilted three ways, and the five maps behind it](finishes.png)

*A test, not a mock-up: the three cards are one shader, run in SkiaSharp, reading the maps below them. The left one is plain
silver foil and the others holographic. The maps were drawn outside Hammock.*

## Goal
A card is more than its colours. Hammock learns three **finishes**, each a greyscale picture that goes with the card and
is worked out card by card like everything else:

| Finish | White means | Print shops call it | In a 3D material |
|---|---|---|---|
| **Foil** | all foil | foil plate, or the reverse as a white underprint | metallic |
| **Gloss** | full varnish | spot UV | clear coat, low roughness |
| **Height** | raised | emboss (with middle grey as flat, also deboss) | bump, displacement, normals |

**Exit:** the lead picks a card with a foil frame that only rares have, tilts it in a window in Hammock, exports the set, and
renders it in their own 3D program without touching a map.

## Decisions
- **A. White always means more.** You never think in underprints. Hammock turns the mask round on export for a printer who needs that.
- **B. A finish comes out of a layer's look.** The **Look** node gets three more inputs, **Foil**, **Gloss** and **Height**, that take
  any picture. So noise, patterns and scattered shapes make foil, and card fields drive it. For the simple case, the
  layer's panel gets a **Finish** row (None, Foil, Gloss, Raised) that covers what the layer covers, with no graph to open.
- **C. Layers above cover the foil beneath.** Text on a foil banner is plain and readable unless told otherwise. A layer can be set to
  **Let finishes through**, which is ink printed over foil: it tints it, as on real foil stock. *The lead's decision, 2026-12-27:* a new layer covers.
- **D. The project chooses its foil:** silver, gold, holographic, or a colour, with a few holographic patterns (plain, sparkle, rays, cracked). It is
  what the 3D window shows. It is one per project, as it is one sheet of stock.
- **E. The 3D window uses no 3D engine.** A card is a thin slab, so one shader can draw it exactly, in the same graphics library as the canvas, with no new
  dependency and no separate graphics code for each system. This replaces the OpenGL/Vulkan surface of architecture §7a. It would be the
  wrong choice for boxes, decks fanned in the hand or scenes; those go to Blender through the export.
- **F. "Foil" is the finish; "Faux foil" stays the printed effect** that looks like it. Both can be on one card.

## 1. Finishes on cards
- The look's new inputs, the Finish row, Let finishes through, the project's foil. A new project format, with its migration. **ADR** for finishes as pictures beside the colour, and for decision C.
- The canvas shows foil as a soft metallic sheen. **View > Finish** shows one mask alone in grey, as Photoshop shows a channel.
- Ready-made: **Foil edge**, **Foil sparkle** and **Raised**, with their recipe cards. Their fronts show foil as the sheen.
- Only foil and gloss need care with see-through layers: a mask is multiplied by the layer's coverage and opacity.

## 2. Export for 3D
**File > Export for 3D…** for the cards selected, or the set. Two ways, both on by default:

- **A folder of maps a card**, trimmed to the cut size and lined up to the pixel, front and back:
  `BaseColor`, `Metallic`, `Roughness`, `Height` (16-bit, so slopes don't step) and `NormalGL` or `NormalDX`, with a mask of the rounded corners (`Opacity`), the gloss alone
  (`Clearcoat`) and the rainbow of holographic foil (`FoilPattern`). *Changed while building it:* the names are the ones 3D programs look for, so Blender connects the maps by itself.
  A choice of normals for **OpenGL** (Blender, Maya) or **DirectX** (Unreal), as the green channel is reversed between them.
- **One `.glb` file a card**: the card as a real object at real size, with rounded corners, thickness, front, back and edge, and the
  materials already connected. Drop it into Blender and it's ready to render. Hammock writes this itself; the format is
  open (glTF 2.0) and small enough not to need a library. Gloss goes in as glTF's clear coat. Holographic foil has no exact match in glTF: it comes
  in as metal, with the pattern in the maps.
- Colour is without lighting, and holds the ink over foil as the tint of the metal. sRGB for colour, plain values for the rest, and the window says which is which.
- **Checks:** the `.glb` passes the Khronos glTF validator in a test run here (not shipped); a card's maps line up with its PNG export; height and normals agree. The
  lead opens one in their own 3D program before this is called done.

## 3. The 3D window
**View > Card in 3D**, and a button on the card window. The current card, front and back, following Cards and Design live.

- **Drag to tilt and spin it**, let go and it settles with a little weight. Dragging down has the face look down, and a preference turns that round (the lead's request). Double-click turns it over. Scroll zooms. Left alone, it can
  sway slowly to show off the foil.
- **Three lightings:** studio, window light, and a dark table with one lamp. Drag with the right button to move the light.
- It shows foil with the stock chosen, gloss as varnish, height as relief with real normals, the card's thickness and a soft shadow.
- **Save picture…** (up to 4K, or see-through background) and **Save turning card…** (a looping GIF or picture sequence; a video would need an encoder and
  isn't in this batch). *Changed while building it:* a GIF always has the scene behind the card, as it can't be softly see-through. Pictures can.
- **Speed:** the shader's cost depends on the window's size, not the card's look, and the maps are only drawn again when the card changes. On a processor alone
  a frame of 800 × 800 took 1.3 s in the test, so it must run on the graphics card. A computer without one gets a small, still view that
  redraws when you let go.

## 4. Print plates (when there is a printer to ask)
*Four printers publish their rules, so this has [its own plan](print-files.md), which replaces what follows.*

- The PDF gets each finish as its own named spot plate, set to overprint, with **Turn round for white underprint**, a choice of greys or solid only, and how far to
  pull the mask in so foil doesn't peek out.
- Preflight: foil thinner than the printer allows, small text knocked out of foil, greys where only solid works.
- It waits for one real print shop's specification. Names, polarity and whether greys work differ between shops, and guessing would cost someone a print run.

## Order of work
1. **Try the 3D window on real graphics cards** first: a hidden test window in a build for the lead, measuring frames on their computer, and on CI's Mac if it has a graphics card.
   If it is too slow or differs between systems, decision E is reconsidered before anything is built on it.
   *Done:* the lead's computer (Radeon RX 9070 XT) draws the card in under 5 ms at any size, in the same picture as the processor. Decision E stands. The test window is gone again.
2. Finishes on cards (part 1), with a thin slice first: one foil layer, seen on the canvas and as a mask.
   - *Done:* finishes in the model, looks, rules and files (format 20), the Finish panel, the project's foil, the sheen and View > Finish (ADR 0062), the guide's page.
   - *Done:* Foil edge, Foil sparkle and Raised with their recipe cards (the deck is on holographic foil), and the exports' word on finishes: a PNG can show them, a PDF
     says it holds the colours alone.
3. Export for 3D (part 2). *Done* (ADR 0063), and checked with the Khronos validator and in Blender 5.3 here. The lead still has to open one in their own program.
4. The 3D window (part 3), with the recipe cards shown in it. *Done* (ADR 0064): the window, its three lightings, Save picture and Save turning card. The lead judges its look and feel.
5. Guide, *What's new*, release. *Done* but for the release, which is the lead's. Print plates are a batch of their own.

## Watch for
- **Foil and the printed preview:** without a foil plate, a home print of a foil card shows only its ink. The export says so.
- **Height from several layers** adds up, held between flat and full. *Changed while building it:* a layer above doesn't flatten what is beneath, as this said. Ink has no
  thickness, and plain text on a raised panel would have cut its letters out of the panel.
- **Memory:** five maps a side at 600 ppi for a 300-card set must be written card by card, never kept together.
- **The look of holographic foil** can only be judged moving, so the lead judges it in the window, not from pictures.

## Not in this batch
Scenes, boxes, decks and booster packs in the 3D window, video files, textured card stock, ray tracing.
