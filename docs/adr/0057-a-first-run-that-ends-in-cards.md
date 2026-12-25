# 0057. New Project leads to a set of cards, from a draft that isn't saved until the end

- **Status:** Accepted
- **Date:** 2026-12-25

## Context
New Project asked for an empty folder and a name, then showed an empty grid. A newcomer had to work out fields, templates and text frames
before seeing a card. The lead asked for a flow that helps a new person make a set from scratch or from a CSV
([plan](../plans/first-run.md)).

## Decision
- **New Project always opens the window**: a spreadsheet, an idea, the example, or, more quietly, an empty project. One way in is easier to find than two.
  Someone who knows Hammock is two clicks from an empty project.
- **The window works on a draft in memory** (`NewGameViewModel`): an ordinary project value, built again from the page being changed. Cancel leaves
  nothing behind, the open project stays open until the new one exists, and Back needs no undoing. The result is made through the same import, layout
  fitting and session code as everywhere else, so nothing made this way is special.
- **A card is drawn beside every page**, by the previews of the New template window (`TemplatePreviews`, now drawing from a `PreviewSource`, which an open project
  and a draft both are).
- **The spreadsheet page asks only what can't be guessed**: which column is the name, and what kind each column is. It sits on the full import
  (`ImportViewModel`), whose other options keep their defaults.
- **The folder is suggested**: one with the project's name inside *Documents/Hammock*. Picking an empty folder was the hardest question for the
  least reason. Another place can be chosen, and Hammock never puts a project among other files.
- **Frames start in several colours.** Fitting a layout makes a swatch for each choice of the field that colours it (`ChoiceColours`), with a fitting one for words like Fire or
  Forest. This holds for New template too. In a new game only, a frame with no field to follow follows the type: an open project isn't recoloured unasked.
- **The example is the starting layouts' own project** (`layouts/project` and `layouts/art`), which already is a finished set of ten. Its art is written into the project's
  folder, in `art`. Card art normally stays outside the project (ADR 0023); an example has no other place to keep it, and snapshots leave that folder alone.
- **A bar offers three things to try** in a project just made. It is one line that closes, not a tour: the guide already explains, and F1 opens it anywhere.

## Consequences
- The example adds about 3.5 MB to the app. Some fonts and pictures are in it twice, in the example and in the packed layouts; sharing them wasn't worth the machinery.
- Changing a starting layout in `layouts/project` changes the example with it.
- The colour words are English. In another language the choices still get colours, only not matching ones.
- Importing into an open project is unchanged, with all its options.
