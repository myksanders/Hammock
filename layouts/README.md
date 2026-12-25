# Starting layouts

The five designed templates that Hammock will offer for a new template, kept as one ordinary Hammock project so they are designed in Hammock itself.
The plan is [docs/plans/starting-layouts.md](../docs/plans/starting-layouts.md).

- `project/` — the project: a template for each layout and ten sample cards. This is the original: change it by opening it in Hammock.
- `art/` — the sample cards' art, drawn by `tools/draw-layout-art.py`. It belongs to Hammock and is under its licence.
- `licences/` — the SIL Open Font License of each font in `project/fonts`.

Before committing a changed project, take out the art folder's path (`"art": {"folder": …}` in `project.json`): it names a folder on someone's computer.
