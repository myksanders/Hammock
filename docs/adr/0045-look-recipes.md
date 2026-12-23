# 0045. Look recipes: keeping and sharing node groups

- **Status:** Accepted
- **Date:** 2026-12-23

## Context
The lead wants to make a look once (a shadow, a glow, a worn-ink treatment) and use it again in any project, and
to share it with other people (2026-12-23). A look's nodes live in a template (ADR 0044) and point into their
project: a colour may be a project swatch, and a card-field node reads a field by its ID. Neither means anything in
another project. A file that comes from someone else is also untrusted input.

## Decision
- **A recipe is a group, kept apart from any project.** `LookRecipe` holds a name, an optional note, and the inside
  of a group (its nodes, wires and ports). Saving a selection of several nodes keeps them as if grouped, with the
  ports grouping would give them; saving one group keeps it as it is. Adding a recipe adds it as a group, so it can
  be opened and changed like the built-in recipes.
- **A recipe carries what it points at, and fits by name.** It lists the swatches its colours use (with their
  colours) and the card fields it reads (name and type). Added to a project, a swatch of the same name there is used
  (so the recipe takes on that project's "Ink"); with none, the carried colour is used as a plain colour. A field of
  the same name is read; with none, the setting is cleared and the node asks for a field. Names match ignoring case
  and spaces at the ends. Nothing is added to the project's swatches or fields: adding a recipe changes only the look,
  in one undoable step.
- **The file is its own small format**, `.hammock-recipe`: JSON with `"hammockRecipe": 1`, the name, note, swatches,
  fields and `"group"` written as looks are in templates. It has its own version number, separate from the project
  format, and a golden file (`tests/Hammock.Persistence.Tests/TestData/recipe-v1.hammock-recipe`) that must keep
  reading. A recipe from a newer Hammock is refused with a message to update; node kinds this Hammock doesn't know are
  kept and pass their picture through, as in projects.
- **Reading a recipe is as strict as reading a project.** Files over 4 MB are refused before they are read; the JSON
  reader has the project reader's depth limit and rules; the recipe must keep the rules a group keeps (unique node
  IDs, one wire per input, no loops) and every swatch and field it points at must be carried. A file that fails gets
  a plain message; nothing in a recipe is run, it only names node kinds Hammock already has.
- **The person's recipes live in a library**: one file each in `recipes/` in Hammock's settings folder, so every
  project sees them, in Add node under "My recipes". Saving under a name already used asks before replacing;
  bringing in a file whose name is taken offers Replace or Keep both. Files dropped into the folder by hand are listed;
  one that doesn't read is left alone, never deleted. Share a recipe with **Share selection as file**; bring one in
  with **Bring in recipe file**, which also keeps it in the library.

## Consequences
- Recipes travel without the project they came from, and keep working as the catalogue grows: kinds are names.
- A recipe's colours follow the receiving project's swatches by name, which is what a designer expects of "Ink"; a
  different colour under the same name is taken as intended.
- Built-in recipes (step 5) can use the same format and library code, shipped with the app.
- Recipes saved in the library are the person's own files: they are not part of any project, its snapshots or its
  undo. Removing one asks first; looks that already used it keep their copy.
