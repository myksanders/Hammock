# 0058. A print setup knows its shop's ink limit (format 18); US poker has its own bleed

- **Status:** Accepted
- **Date:** 2026-12-26

## Context
Planning the [print test](../plans/print-test.md) turned up two gaps. Print shops refuse a file, or smear it, when the four inks add up to more than
their limit, and preflight didn't look. And American card printers cut 2.5 × 3.5 in, with ⅛ in of bleed, which is a little more than
our 63 × 88 mm with 3 mm: the exported pictures were too small for them.

## Decision
- **The limit belongs to the print setup** (`PrintSetup.InkLimit`, percent, or null for no check), beside the profile it comes with: another shop, another
  limit. It starts at 300, which suits most coated card. This is project format 18; older setups get 300 too, as it only adds a warning.
- **Preflight checks colours, one by one**, with the conversion the PDF itself uses (`InkUse` over `PrintColours`): shapes' fills and outlines,
  text and the line around it, and the parts of a look that print as ink. Each counts for its opacity, so a faint shadow isn't an alarm.
- **It doesn't add up what lies over what.** That needs the whole card drawn in inks at full size, for a rare case. Pictures are left out as well: the
  profile already keeps them within what its paper takes. The guide says so.
- **Without a profile nothing is checked**: an RGB PDF has no inks to count.
- **Bleed follows the size** (`Template.BleedFor`): ⅛ in for US poker, 3 mm for every other size. A starting layout fitted to US poker is stretched to
  fill the wider bleed. Existing templates keep theirs.

## Consequences
- A colour typed in CMYK with too much ink is found before the shop finds it. Colours chosen in RGB rarely are over, since the profile limits them.
- A project saved in 0.21 can't be opened in 0.20 (it says so), as with every format change.
- Poker stays 63 × 88 mm and the default. A template made before keeps its size: moving one to US poker is still by hand.
