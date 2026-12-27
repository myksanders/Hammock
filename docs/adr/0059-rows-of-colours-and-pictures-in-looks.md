# 0059. Looks hold rows of colours and the project's pictures (format 19)

- **Status:** Accepted
- **Date:** 2026-12-27

## Context
The [new nodes](../plans/nodes-materials.md) need two kinds of value that a node couldn't hold (ADR 0044): a gradient with more than two or three
colours, and a texture from the project's own pictures. A look can also use pictures no layer shows, which nothing that gathers a project's pictures
knew to look for.

## Decision
- **A row of colours is one setting** (`ColoursSetting`: colours, each at a place from 0 to 1), not a wire and not a node per colour. The two ends keep
  their inputs, so they can still come from a card or a swatch by wire; the row is what lies between them. Empty, a gradient draws exactly as before.
  Swatches in a row are used, changed, carried by recipes and matched in other projects as any other colour is: a value says which colours it holds
  (`LookValue.Colours`, `MapColours`), so nobody lists the kinds of value that have some.
- **A picture is named, as a layer names it** (`AssetSetting`): its path in the project's assets folder, never a path outside it.
- **A drawing says which pictures it needs, looks included.** `DisplayList.Pictures()` and `Arts()` give the pictures nodes use beside those layers
  show, each at the size it is drawn. Loading, export, print, the printer's folder and preflight all go through these, so none needed a rule of its own.
  A kept look is drawn again when a picture it uses changes.
- **A shared recipe doesn't carry its pictures.** They may be large, or not the sharer's to give away. Only the name travels: a project that has a
  picture of that name uses it, and otherwise the node says that its picture is missing and gives nothing, as an art-less card's art does.
- This is **project format 19** (nothing in older projects changes) and **recipe format 3**, which is written only for a recipe that holds either
  value; every other recipe is still written so that older Hammocks can read it.

## Consequences
- The next part of the plan can put a row of colours on any node (`OptionType.Colours`), and gets the panel's editor, swatches and files with it.
- A project saved in this version can't be opened in an older one (it says so), as with every format change.
- A starting layout takes the pictures its looks use along with those its layers show.
