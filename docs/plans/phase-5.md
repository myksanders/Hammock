# Phase 5 plan — The look graph: node-based effects

> Status: **agreed**, 2026-12-23; decisions below were made by the project lead. Questions under "Still to decide"
> come back to the lead when the work reaches them. Builds on the template model of `docs/architecture.md` §5 and the
> vision's §5.4 ("geometry nodes"). This plan replaces a first draft from the same day that put a logic editor first.

## Goal
A new way to make a card's look: instead of a panel of fixed effects with sliders, the maths behind effects is the
medium. A layer's look flows through a graph of small, honest operations (blur, offset, grow, distance from an edge,
height turned into light, noise, gradient maps, blend modes, masks) that can be combined in ways no one planned.

Two things set it apart from a layer-style panel:
- **The look can differ per card.** Nodes read card data, and noise is seeded by each card, so every card's worn
  edge is different, a bevel's depth follows rarity, a glow follows cost. A panel stamps one look on every card; a
  graph works it out for each.
- **The classic effects are recipes, not black boxes.** Drop shadow, inner shadow, glows, bevel and emboss, colour
  adjust and overlays ship as node groups built from the same primitives. One click adds one; opening it shows how it
  works, and it can be taken apart and changed. If a classic effect can't be built from the primitives, the
  primitives are wrong.

**Exit:** the classic effects built entirely from primitives, and at least one look on the lead's cards that a
layer-style panel can't make.

What "done" looks like to the lead, concretely:
1. Select the card name in the Design tab. Under the canvas, the node panel shows its look graph: the layer comes
   in, the result goes out to the card.
2. Add **Drop shadow** from the add menu: one node, and the name has a shadow. Open it: inside are *alpha → offset →
   blur → colour → behind the layer*. Change the blur to a **Grow** before the blur, and the shadow becomes a hard
   outline glow.
3. Wire **Noise** (seeded per card) into a mask on the frame's edge: flip through cards in "Preview with" and each
   card's edge wears differently. Wire **Card field: Rarity** into the bevel's depth: rares stand prouder.
4. Every wire shows a small picture or value of what flows through it, for the card being previewed.
5. Export a PDF: shapes and text stay sharp vector; everything soft prints as a picture at the setup's resolution.

## Decisions by the lead (2026-12-23)
- **A. A node graph is the way effects are made**, not a layer-style panel: the maths is exposed so it can be
  explored and misused. The classic effects ship as openable recipes built from primitives.
- **B. The first recipes:** drop shadow, inner shadow, outer glow, inner glow, bevel and emboss, colour adjust (hue,
  saturation, brightness), colour overlay and gradient overlay.
- **C. The node editor is a panel under the canvas** in the Design tab, like Blender's shader editor: canvas above,
  the selected layer's graph below, the card updating as you wire.
- **D. Soft results print as pictures at the print setup's resolution**, as Illustrator does: shapes and text stay
  vector; anything soft (blur, light, noise) is drawn at the setup's ppi and converted like other pictures.
- **E. The forms stay as they are.** Field bindings, Show only when and variant rules keep doing card logic and are
  not migrated into graphs. Logic nodes (card field, compare, switch) belong in the look graph because they make
  per-card variation possible, not to replace the forms.
- **F. A thin slice first:** one effect working end to end (screen, gallery, PDF) before the catalogue widens.

## Principles for the graph
- **Two kinds of picture flow through it, kept apart:** *shapes* (paths: offset, round corners, combine), which stay
  vector all the way to the PDF, and *images* (soft, per-pixel), which print as pictures (decision D). Values
  (numbers, colours, text, yes/no) drive both. Ports and wires are typed and coloured by kind; a wire that can't
  connect says why.
- **Physical units, never pixels.** Every size is in mm or pt, so the same graph gives the same look at 60 ppi on
  screen and 300 ppi in print.
- **Pure and repeatable.** The same card gives the same picture every time; random nodes are seeded by the card (and
  a seed setting), never by the clock.
- **Never breaks a card.** A node that can't work (a field that's gone) passes its input through and is marked in the
  panel.
- **Every edit is undoable**, like every other change to a document.

## Steps

### 0. Experiment: can it keep up? (a spike, kept out of production code) ✅
Skia gives us two kinds of building block, and the spike tries both:
- **Built-in image filters**, which chain as a graph already: blur, offset, grow and shrink, colour matrix, blend,
  lighting (distant, point and spot; diffuse and specular, from alpha as height: a bevel's core), displacement,
  convolution, and seedable Perlin noise.
- **Runtime effects in SkSL**, Skia's GLSL-like shading language: shaders, colour filters and blenders written as a
  few lines of maths, for anything Skia lacks (gradient maps, cellular noise, our own light models). SkiaSharp doesn't
  expose a runtime shader as an image filter, so an SkSL node receives its layer drawn to an offscreen image.

The spike builds one per-card look from them: a drop shadow on the name (alpha → offset → blur → colour → behind), a
lit bevel on the frame, wear from Perlin noise seeded per card, and an SkSL gradient-map node fed by an offscreen
image, all sized in mm. It measures, on the CPU as thumbnails and print draw today:
- **canvas:** one card at canvas size redrawn as a slider moves (frame time, median and slowest);
- **gallery:** 300 cards at thumbnail size, one thread and all cores;
- **print:** cards at 300 ppi (time and memory);
- **resolution independence:** the 300 ppi picture scaled down matches the screen-size one;
- **repeatability:** the same card draws identically twice; different cards' seeds differ.

The outcome decides how nodes are drawn (filter chains, SkSL, or both) and goes into the ADR. Drawing on the
graphics card (the canvas through Avalonia) is not measured here; the CPU numbers are the floor.

*Done (`spikes/LookGraph`, findings in `spikes/README.md`): it keeps up, with three conditions. Skia's lighting and
Perlin noise are too slow on the CPU (a bevel: 650 ms at canvas size), so heavy nodes are SkSL (the same bevel: 86
ms) and noise comes from baked seamless tiles shifted by each card's seed. Blur, offset, colour and blend stay
built-in filters (a drop shadow: 2 ms). And the canvas keeps each layer's look, redrawing only what changed: moving a
slider then takes 8 ms a frame. 300 thumbnails take 4.3 s on 4 cores; a card at 300 ppi, 0.3 s. Every operation
gives the same look at every resolution, and the same card draws identically every time.*

### 1. The graph model and engine (format 14) ✅
- `LookGraph` per layer: nodes (kind, settings, position on the panel) and typed links. Node groups (a recipe is a
  group) can be opened and edited in place.
- Format 14 with migration and golden files; ADR for the graph, its types and how it's drawn.
- The engine in Evaluation: evaluates a layer's graph for a card into display-list operations (shapes stay shapes;
  image results become effect groups), memoized, with a node catalogue registered in code.

*Done (ADR 0044): the graph, its groups and per-layer looks in the model; format 14 with golden files; the node
catalogue and engine in Evaluation (drop shadow's parts and value nodes so far); every graph edit undoable through
`LookCommands`. Nothing shows yet: the panel is step 2 and drawing is step 3.*

### 2. The node panel ✅
- Under the canvas (decision C), resizable, opened with **View > Node Editor** or from the layer; shows the selected
  layer's graph.
- Custom-drawn: pan and zoom, nodes with typed, coloured ports, curved wires, drag to connect, box select, move,
  duplicate, delete, frame all; **Add node** with search at the pointer (Shift+A, as in Blender; also right-click).
- **Live previews:** small pictures on image wires and values on value wires, for the card in "Preview with".
- Open a group to edit inside it, with a bar to step back out (as isolation mode does on the canvas).

*Done: the panel under the canvas (View > Node Editor, Ctrl+Alt+N, or Edit look… on a layer), custom-drawn with
typed port colours, wiring, box select, moving, groups opened in place with crumbs, Add node search, and a side panel
for the chosen node's name, mute and settings. Every edit is undoable. Value wires show their value for the preview
card; pictures on picture wires wait for step 3, which draws looks.*

### 3. The first slice: drop shadow, end to end
- Nodes: **Layer in**, **Alpha**, **Offset**, **Blur**, **Fill with colour**, **Behind** (composite), **Out**.
- **Drop shadow** as a recipe built from them.
- Drawn on the canvas, in thumbnails and card windows, in PNG export, and in the PDF as a picture at the setup's
  ppi, CMYK through the profile, proofed in soft proof. Golden pictures, and the PDF-versus-screen comparison.
- The canvas and pasteboard account for a look that reaches past the layer.

*Done: looked layers draw through their effect on the canvas, in thumbnails, card windows, PNG export and the PDF
(ADR 0046). In print the layer stays vector and a one-colour shadow prints in its exact inks through a soft mask at
the setup's picture resolution; other soft parts print as pictures through the profile. Drop shadow is a built-in
recipe under Effects in Add node. Picture wires show small pictures of the layer at that point. A shadow reaching past
the bleed shows on the pasteboard. Checked by a golden picture, PDF-versus-screen comparison and PDF structure tests.*

### 4. The primitive catalogue
- **Image:** blur, offset, grow and shrink (dilate and erode), distance from edge, height to normal, light (angle,
  height, colour; with a project-wide light, as Photoshop's global light), noise (value, cellular; seeded per card),
  gradient map, levels and curves, hue/saturation/brightness, invert, threshold, blend (normal, multiply, screen,
  overlay, soft light, colour dodge and burn), mask, composite (in front, behind, inside, outside).
- **Shape:** offset outline, round corners, combine (union, subtract, intersect), outline to shape.
- **Value:** constant (number, colour, text, yes/no), card field, compare, switch by value, maths, mix colours,
  random (seeded per card).
- Each node gets a golden picture.

*Done (ADR 0047): looks draw node by node into pictures at the drawing's resolution, kept between redraws; every node
above, plus text and yes/no constants, compare text, choose by key and switch for each kind of value. The project has
one light (format 15) that light nodes use unless told otherwise. Noise and random are seeded by the card's ID. Shapes
flow on their own wires from the layer's outline and print as vector paths in their own inks. Each node that gives a
picture or a shape has a golden picture; values are checked by tests. Mixing an RGB colour with a CMYK one is refused
(it would need the print profile), and the node says so.*

### 5. The classic effects as recipes
- The recipes of decision B, built only from primitives, with Photoshop's familiar settings exposed on the group
  (colour, opacity, angle, distance, spread, size, depth, soften, highlight and shadow) so a one-click effect feels
  as easy as a panel.
- Golden pictures of every recipe, shown to the lead.

*Done (ADR 0048): all nine effects of decision B (bevel and emboss as two), each a group with its settings on it; a
recipe now keeps the values set on its group (recipe format 2). New primitives: solid colour, gradient, direction,
scale length, a light's highlights or shadows, distance across an edge. Pictures between nodes are half floats and
distances follow the drawn edge, so bevels don't band or stripe. Shadows and glows blend normally so they keep
printing in their own inks.*

### 6. Print, preflight and speed
- Preflight notes soft results that print at a low resolution, and graphs that take long to draw.
- Gallery and export stay responsive with heavy graphs: per-card caching keyed by the graph and the card's values.

*Done (ADR 0049): print draws each different look once and stores it in the PDF once, keyed like the screen's cache by
the look worked out for the card and the layer's drawing; copies and looks the same on every card cost nothing more
(40 cards with one bevel: 3.5 s and 1 MB before, 0.2 s and 44 KB after). Soft parts print with at most 12 million
pixels, at a lower resolution rather than failing. Preflight names looks that the bound lowers, and notes looks that
will take 20 seconds or more to draw for the whole PDF. The gallery already drew in the background and shared looks
between cards, and is unchanged.*

### 7. The exit test
- The lead builds at least one look on real cards (data kept in `private/`) that a layer-style panel can't make.

## Still to decide (asked when the work gets there)
- The look of the node panel (node colours by category, wire style, preview size): shown as pictures before it's
  final.
- Whether users can save their own groups as reusable recipes across projects this phase, or later.
- Looks on a whole card (a vignette over everything), or only on layers.
