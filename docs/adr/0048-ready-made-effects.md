# 0048. Ready-made effects, group settings and precise pictures between nodes

- **Status:** Accepted
- **Date:** 2026-12-23

## Context
Phase 5 step 5 adds the classic effects of decision B (drop and inner shadow, outer and inner glow, bevel and emboss,
colour adjust, colour and gradient overlay) as recipes built only from the catalogue's nodes. To feel as easy as a
picture editor's layer style panel, each needs its familiar settings in one place. A group's inputs could already be
wired from outside or set on the group node in a project (ADR 0044), but a recipe kept only its inside: a group saved
as a recipe lost the values set on it. Building the effects also showed that a steep bevel picked out the 8-bit steps
of the pictures between nodes as stripes.

## Decision
- **A recipe keeps the values its group gives its own inputs** (`LookRecipe.Settings`), added back on the group when
  the recipe is used and matched to swatches and fields by name like any other value (ADR 0045). The recipe file
  writes them under `"group": { "settings" }` as format 2; a recipe without them is still written as format 1, so
  older Hammocks open everything they can. Projects need no new format: a group node's settings were already kept.
- **The effects are groups whose ports are the panel**: colour, opacity, angle, project light, distance, spread or
  choke, size, depth, soften, altitude, highlight and shadow colours and opacities, as a picture editor names them.
  Anything else (a blend mode, a gradient's style) is a node inside, there to change by opening the group.
- **A few primitives make that possible**: *Solid colour*; *Gradient* across the layer's box; *Direction* (an angle
  and a distance as a move away from the light, following the project light); *Scale length* (a percentage of a
  length, for spread as a share of size); Light's *Part* (highlights or shadows only, for a bevel's two sides); and
  distance *across* the edge (for an emboss). An angle row on a node or group that follows the project light edits
  the project light, as Photoshop's "Use global light" does.
- **Shadows and glows blend normally**, not multiplied or screened as a picture editor does by default, so the split
  of ADR 0046 still prints them in their colour's own inks. Bevels blend their highlights by screen and their shadows
  by multiply and print as pictures.
- **Pictures between nodes are half floats** (RGBA F16), and the nodes that work on pixels read and write floats; the
  result is turned back into bytes once, at the end. **Distance from edge measures to the drawn edge itself**: from the
  pixels just across it, placed within each by its coverage and direction (Gustavson and Strand's anti-aliased distance
  transform), trying the neighbours of the nearest so the distance doesn't jump along a slanted edge.
- **Each effect has a golden picture**, listed from the built-in recipes, so a new one fails the tests until it has one.

## Consequences
- A shared drop shadow set to someone's liking arrives as they set it; a format 2 recipe asks an older Hammock to
  update instead of quietly dropping its values.
- Bevels, glows, levels and curves have no banding, at the cost of twice the memory while a look is drawn and a little
  more time for the arithmetic nodes; the kept pictures stay bytes.
- Effects are plain groups: anyone can open one, see how it is made and change it, and the tests check each through the
  same engine as a hand-built look.
