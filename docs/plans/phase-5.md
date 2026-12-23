# Phase 5 plan — Node graphs and layer effects

> Status: **agreed**, 2026-12-23; decisions A to D below were made by the project lead. Questions under "Still to
> decide" come back to the lead when the work reaches them. Builds on the template model of `docs/architecture.md` §5
> (bindings, variant rules, effect stacks as graphs) and the vision's §5.4 ("geometry nodes").

## Goal
Logic and effects without limits, while simple cases stay simple:
- **node graphs**, Blender-style, for the logic behind a layer: "frame colour from Faction, unless Rarity is Mythic,
  then gold", worked out from card data and drawn live as you wire;
- **layer effects**: drop and inner shadow, outer and inner glow, bevel and emboss, colour adjust and overlays, that
  print right;
- **one model, two views**: the friendly forms (field bindings, Show only when, variant rules, the effects panel)
  are graphs underneath and open as graphs to go further.

**Exit (from the roadmap):** the frame-colour and effects logic of the lead's game expressed entirely in graphs.

What "done" looks like to the lead, concretely:
1. Select the frame layer in the Design tab. Under the canvas, the node panel shows its graph: wire **Card field:
   Faction** → **Colour by value** (Fire → red, Water → blue, otherwise grey) → the layer's **Fill**. Flip through
   cards in "Preview with" and the frame changes colour; every wire shows the value flowing through it for that card.
2. Add an **If** node: when Rarity is Mythic, gold instead. Undo takes back each step.
3. A variant rule made earlier with the form opens as a graph, and still works the same.
4. Give the card name a drop shadow and the frame a bevel, from a Layer Effects list like Photoshop's. Tweak them on
   the card. The glow's colour comes from Faction, wired in the node panel.
5. Export a PDF: the effects print as they look, text and shapes stay sharp vector.

## Decisions by the lead (2026-12-23)
- **A. The graph editor comes first**, effects after it: the engine and editor are built and proven on property logic
  (colours, visibility, opacity, text) before effects arrive as nodes.
- **B. First effects:** drop shadow, inner shadow, outer glow, inner glow, bevel and emboss, colour adjust
  (hue, saturation, brightness), colour overlay and gradient overlay.
- **C. The node editor is a panel under the canvas** in the Design tab, like Blender's shader editor: canvas above,
  the selected layer's graph below, the card updating as you wire.
- **D. Effects print as pictures at the print setup's resolution**, as Illustrator does: shapes and text stay vector;
  each soft effect (shadow, glow, bevel shading) is drawn at the setup's ppi and converted like other pictures.

## Steps

### 1. The graph model (format 14)
- `Graph`: nodes (kind, settings, position on the panel), links from an output port to an input port. Stored per
  template, owned by a layer: one graph per layer drives any of its properties.
- Port types: Number, Text, Bool, Colour, Length, Paint, Choice value, and later Image/Effect. A link is allowed only
  between compatible types (a Number may feed Text; nothing feeds a Colour but a Colour).
- Every edit is a transaction (add, move, connect, disconnect, change a setting, delete): undo for free.
- Format 14 with migration and golden files; ADR.

### 2. The graph runtime (Evaluation)
- Pure, evaluated per card with memoization; a node catalogue registered in code, so it grows without touching the
  runtime.
- First nodes:
  - **Input:** card field, card's set, constant (number, text, colour, yes/no).
  - **Logic:** compare (is, contains, greater than…), and, or, not, **If** (choose between two values),
    **Switch / Value by choice** (a table: value → output, with "otherwise"), **First non-empty** (fallbacks).
  - **Number:** add, subtract, multiply, divide, min, max, clamp, round, map range.
  - **Text:** join, upper/lower case, length, contains, replace.
  - **Colour:** mix, lighten/darken, hue shift, saturation, from swatch, from text (a name, #hex, CMYK).
- **Layer output** node: one input per property the layer has (fill, outline colour, text colour, opacity,
  visible, text…). Unconnected inputs keep the template's value.
- Order with what exists: bindings and Show only when, then graphs, then variant rules (unchanged until step 5).
- Errors never break a card: a node that can't work (no such field, a word that names no colour) passes nothing on,
  and the layer keeps its own value. The panel marks the node.

### 3. The node panel
- Under the canvas in the Design tab (decision C), resizable, shown with **View > Node Editor** or a button on the
  layer; it shows the selected layer's graph.
- Custom-drawn: pan and zoom, nodes as boxes with ports coloured by type, curved wires, drag a wire to connect
  (refused with a reason if the types don't fit), box select, move, delete, duplicate, frame all.
- **Add node** menu with search, at the pointer (Shift+A, as in Blender; also right-click).
- **Live values:** each wire and output shows its value for the card chosen in "Preview with".
- Uses the theme's palette keys; icons from Tabler via `tools/make-icons.py`.

### 4. Property graphs on the card
- A layer whose property is driven by a graph shows it: a mark in the layers panel and in Properties (as bindings do
  now), and double-clicking it opens the graph.
- Gallery, card windows, PNG and PDF export all use the same evaluated cards: no separate path.

### 5. Friendly forms open as graphs
- Field bindings, Show only when and variant rules become graphs underneath: **Open as graph** turns one into nodes
  that work exactly the same. While a graph still has a form's shape, the form edits it; once extended past that, it
  shows "Edited as a graph" with a button to open it.
- Existing projects migrate without changing how any card looks (golden cards before and after).

### 6. Effect stacks: the model and the renderer
- Effects are nodes in the layer's graph: the layer's look flows through a chain (Layer → Drop shadow → Bevel →
  Output), in order, each with an on/off switch. Effect settings are ports, so any of them can be wired to card data.
- The display list gains effect groups. On screen, Skia draws them (blurs, shadows, lighting for bevels).
- Effects reach outside the layer (a shadow's spread): drawing bounds and the pasteboard take that into account.
- Golden pictures of every effect, shown to the lead.

### 7. Layer effects
- The effects of decision B, with Photoshop's settings and defaults: blend mode where it matters, colour, opacity,
  angle (with a project-wide light angle, as Photoshop's "Use global light"), distance, spread, size, choke, depth,
  soften, highlight and shadow colours.
- **Layer Effects** panel: the friendly form for the chain (a list with eye toggles, add, reorder, settings), on
  shapes, text frames, pictures, groups and art frames.
- Effects on text follow each card's text: a drop shadow under a long name grows with it.

### 8. Effects in print
- In the PDF (decision D), each effect is a picture at the setup's ppi, placed under or over the vector layer as it
  belongs, CMYK through the profile when the setup has one. Soft proof shows effects proofed too.
- Preflight notes when effects print as pictures at a low resolution.
- The PDF-versus-screen comparison test covers effects.

### 9. The exit test
- The lead rebuilds the game's frame-colour and effects logic as graphs, with the real data kept in `private/`.

## Still to decide (asked when the work gets there)
- The look of the node panel (node colours by category, wire style): shown as pictures before it's final.
- Whether users can group nodes into their own reusable nodes this phase, or later.
- Effects on whole cards (e.g. a vignette over everything), or only on layers.
