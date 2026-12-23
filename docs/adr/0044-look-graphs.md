# 0044. Look graphs: node-based effects per layer (format 14)

- **Status:** Accepted
- **Date:** 2026-12-23

## Context
Phase 5 makes effects with a node graph (decision A): a layer's look is built from small operations wired together,
and the classic effects (drop shadow, glows, bevel) are recipes made of them. The step 0 spike (`spikes/LookGraph`,
findings in `spikes/README.md`) showed this keeps up on the CPU on three conditions: heavy per-pixel work (light,
noise) is written in SkSL, noise comes from baked seamless tiles, and the canvas keeps each layer's evaluated look.
This records how the graph is held, saved, worked out and drawn.

## Decision
- **A look belongs to a layer.** `Template.Looks` holds at most one `LookGraph` per layer, as show conditions do;
  removing a layer removes its look, duplicating copies it. A symbol's drawing can't hold looks (it looks the same
  on every card and draws inline in text).
- **The graph is data.** A `LookNode` has an ID (unique within its graph), a kind name ("picture.blur"), a place on
  the node panel in panel units, settings by name, an optional label, and a muted flag. `LookLink`s join an output
  to an input; an input takes one wire. Settings are typed values (number, length, colour, yes/no, text, card field,
  choice): an input's setting is used while nothing is wired to it, and sizes are lengths, never pixels.
- **A group is a node holding a graph**, with ports declared on its inner graph and shown there by group input and
  group output nodes. Recipes are groups, so they can be opened and changed. Grouping and ungrouping keep the look.
- **The node catalogue lives in Evaluation, in code.** Each kind declares typed inputs (with defaults), outputs,
  options and a pure function. Port types keep pictures, shapes and values apart; a wire must join the same types and
  never make a loop (`NodeCatalogue.CanConnect`). The model checks only structure, so a kind the catalogue doesn't
  know, from a newer Hammock, opens, saves unchanged and passes its input through.
- **Working out a look is cheap and pure.** `LookEngine` pulls values backwards from the look's output for one card,
  so unused nodes cost nothing, and gives an `Effect`: a tree of operations in physical units (blur, offset, alpha,
  fill, opacity, blend). Records compare by value, so the effect is its own cache key. Card fields and, later, seeds
  are read here.
- **A graph never breaks a card.** A node that can't work for a card (muted, unknown kind, field gone, a sum with no
  answer, a choice it doesn't have, a wire of the wrong type) passes its first input of the wanted type through, and
  a `LookProblem` names it, with its path through groups, for the node panel. Deleting a field takes it out of the
  nodes that read it and warns, as other uses do.
- **Drawing is Rendering's.** It turns an `Effect` into pixels at the resolution it draws, building light effects
  from Skia's built-in image filters and heavy ones from SkSL runtime effects, with noise from baked tiles. The canvas
  keeps each layer's drawn look keyed by its effect and resolution, redrawing only what changed. Print draws soft
  results as pictures at the setup's resolution while shapes and text stay vector (decision D).
- **Format 14.** Template files gain `"looks"`, left out when there are none, so format 13 projects need nothing but
  the new number. A node is `{id, kind, at, label?, muted?, settings?, group?}`, a setting `{name, <type>: value}`, a
  link `{from, output, to, input}`.
- **Every edit is undoable.** `LookCommands` makes each change one edit with its label; dragging nodes or values is a
  gesture, one undo step when released.

## Consequences
- Port and option names are the kinds' own keys, never shown: the node panel shows translated names, so renaming a
  port in the UI never changes files, but renaming a key needs a format change.
- Renaming a field's choice doesn't yet reach nodes that compare with it; that comes with the comparison nodes
  (step 4), as `RenameChoicesInRules` does for rules today.
- Turning a text frame into outlines doesn't yet carry the frame's look to its new layer; step 3 handles it.
