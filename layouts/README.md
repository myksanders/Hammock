# Starting layouts

The five designed templates that Hammock offers for a new template, kept as one ordinary Hammock project so they are designed in Hammock itself.
How they work: [ADR 0056](../docs/adr/0056-starting-layouts.md).

- `project/` — the project: a template for each layout and ten sample cards. This is the original: change it by opening it in Hammock.
- `packed/` — a file for each layout, which is what goes into the app: its template, fonts and pictures, and one sample card with its art.
- `art/` — the sample cards' art, drawn by `tools/draw-layout-art.py`. It belongs to Hammock and is under its licence.
- `licences/` — the SIL Open Font License of each font in `project/fonts`.

The project and `art/` are also the example game that New Project offers (ADR 0057).

After changing the project, pack the layouts again and look at the pictures the tests make of them:

```bash
HAMMOCK_PACK_LAYOUTS=1 dotnet test --project tests/Hammock.App.Tests -c Release
```

Then run the tests without it (`HAMMOCK_APPROVE_GOLDEN=1` approves the new pictures). A new layout also goes in `ShippedLayouts.Files`.

Before committing a changed project, take out the art folder's path (`"art": {"folder": …}` in `project.json`): it names a folder on someone's computer.
