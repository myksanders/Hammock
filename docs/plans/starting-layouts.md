# Starting layouts: designed templates to begin from

**Status:** built for 0.20 as proposed (ADR 0056); the lead approved the five designs as they are, 2026-12-25. Asked for 2026-12-25: design the layouts, ship them in 0.20,
and be able to save them once they are polished. It is step 2 of [First run](first-run.md).

![The five layouts, each with two sample cards](starting-layouts.png)

## The five
| Layout | The idea | Type |
|---|---|---|
| **Classic** | A bookplate in a coloured mount. The scooped corners are one corner, mirrored to four | Almendra, Spectral |
| **Full art** | The picture is the card; words sit in a fade, inside a hairline | Marcellus, Alegreya Sans |
| **Unit** | Slanted and fast. Attack is a blade and health a shield, so they can be told apart without reading | Barlow, Barlow Condensed |
| **Saga** | A page of a chronicle: chapters hang on a thread beside a tall arched window | IM Fell English SC, Crimson Text |
| **Sideways** | A railway poster for places and events | Zilla Slab |

They share one set of swatches. A field colours the frame: here Realm, with a swatch for each of its values. Costs, badges and chapters hide on
cards without them, long names and rules shrink to fit, and every layer is named and in a folder.

They were tried with a 40-letter name and rules of about 55 words, and with almost nothing filled in. Rules that long fit only in Classic; the others hold about 35 words.

## The lead works on them now, in Hammock 0.19
The layouts are an ordinary project (`layouts/project`). The lead opens a copy, changes anything, and sends the folder back. That copy replaces
the one here, so what ships is what the lead designed, not something redrawn in code.

## What 0.20 adds
1. **A layout file** (`.hammock-layout`): a one-template project in a single file, with the fields, swatches, fonts and pictures the template uses. Because it is
   a project inside, old ones keep opening as the format moves on, like any project.
2. **Save as Starting Layout…** in the template's menu. It goes in the person's own layouts, beside their look recipes, for every project to use.
   Saving again under the same name asks, then replaces it. The file can be shared.
3. **New template… becomes a gallery**: Empty, the five, the person's own, and copies of the project's templates. Each is drawn with a card from the person's
   own set.
4. **Matching fields.** Hammock matches by name first (*Cost*, *Name*), then by common other words (*Title*, *Mana*, *Text*) and kind of field.
   A short list shows each match and lets it be changed. A layer left without a field goes, so no empty badges are left behind.
5. **Everything the layout needs comes along**: its fonts and pictures into the project, and its swatches under their names. A swatch the project
   already has by that name keeps the project's colour. Making the template is one undo step.
6. **Hammock's own layouts ship as those same files**, packed from `layouts/project`. (Built differently: the packed files are committed, and a test checks them against the project; ADR 0056.) A test opens each one, fits it to sets with other
   fields and with none, and compares its picture with an approved one.

## Along with it
- **The Mac build tries again.** GitHub cancels a Mac job when no machine is free for 15 minutes. A scheduled retry restarts it for the newest release until it is built.
- The ten sample cards can become the example game of the first-run flow. That comes after, not in 0.20.

## Order of work
1. The file, saving and the library. 2. The gallery and matching. 3. Packing the five, with the lead's changes. 4. The guide and the Mac retry.

## For the lead to decide
- **A. The designs**: anything to change, drop or swap.
- **B. Card sizes.** The layouts are 63 × 88 mm. *Proposed:* for a set of another size, 0.20 scales the layout evenly to fit, stretches backgrounds and full-bleed art
  to the edges, and says that it did. Layouts drawn for other sizes can be added later.
- **C. Layers without a field.** *Proposed:* they are left out. The other way keeps them, showing placeholder words to link later.
