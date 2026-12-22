# Between Phase 3 and Phase 4: the lead's 0.9.0 notes

> Status: **agreed**, 2026-12-22. The lead used 0.9.0 and wrote notes; Claude sorted them into fixes, things
> that existed but couldn't be found, and new work; decisions Q–T below were made by the lead. Phase 3's exit
> (the lead's real set) is still the lead's to judge.

## Decisions by the lead (2026-12-22)
- **Q. Symbols are edited in place, not in a workspace of their own.** Double-clicking a symbol shows it alone on
  its own artboard in the Design canvas, with the same tools, and every card using it updates. The workspace keeps
  the name **Design**. Hammock doesn't try to replace Illustrator, but it should spare the lead round trips out of
  the app and back wherever it reasonably can.
- **R. One current card for the whole project.** The card selected in Cards (grid or gallery, filtered or not) is
  the card Design previews, and choosing one in Design's "Preview with" selects it in Cards.
- **S. A return in card text starts a new paragraph,** with the paragraph spacing of its style, as in InDesign;
  Markdown bulleted lists (`- `) become bulleted paragraphs.
- **T. Smart selection, as in Figma:** evenly spaced selected items can be respaced together.

## The 0.10 release: fixes and findability
Small, daily-use changes, shipped together as 0.10.
1. ✅ **Small fixes.** "Preview with" keeps one width (long names end in "…") and marks cards whose text doesn't fit
   with ⚠; Find cards gets a clear button (and Esc); ordinary messages fade after 6 s or on a tool switch, while
   failures (a project that couldn't be saved) stay until closed; the Layers panel has one delete button at its
   foot instead of one per row; the Symbols panel is a grid of pictures with `{Name}` under each.
2. ✅ **Selection shows in the Layers panel** for layers inside closed groups and folders too (they open and scroll).
3. ✅ **Findability.** An empty card grid offers **Add a field** and **Import CSV…**; Cards gets an import button;
   the pointer just outside a selection's corner shows a rotate arrow; the card grid's toolbar wraps in a narrow
   panel instead of the search box covering its buttons.
4. ✅ **One current card** (decision R).
5. ✅ **Transforms the Illustrator way:** a 9-point reference square beside X, Y, W and H, centre by default, so
   rotation and scaling typed in the panel turn about the chosen point instead of the top-left corner.
6. ✅ **Paragraphs and bullets in card text** (decision S): a return starts a paragraph; a line break inside one is
   Shift+Enter in Hammock's editors (a backslash at the end of the line in a sheet, as Markdown writes it); `- `
   lists show as bulleted paragraphs with a hanging indent. A paragraph style gains space between paragraphs and
   the bullet's look. A project format change, with a migration; projects look the same until a space is set. Only `- ` makes a bullet (`+ 2` and `* x` stay card text); format 11, ADR 0035.

## Next: the canvas batch
After 0.10 and before Phase 4 (Print): the lead's choice, 2026-12-22.
- The pasteboard: objects outside the card stay visible (faded) and selectable; export and print still stop at
  the bleed.
- Double-click a group to work inside it (isolation mode), with a path across the top.
- Guides dragged from rulers; smart snapping with distances and equal spacing; smart selection (decision T).
- Gradients edited on the canvas: start and end, midpoints between stops, radial centre and radius.
- Direct Selection on a rectangle or ellipse offers to turn it into a path; live shapes stay live otherwise,
  since their corner radius and sizes can follow card data.
- Editing symbols in place (decision Q).
- **Type → Create Outlines:** text becomes paths (for fixed lettering such as a logo, which can then be a symbol).
  Phase 4's PDF needs the same glyph outlines.
