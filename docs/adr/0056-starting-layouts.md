# 0056. Starting layouts: a one-template project in a file, fitted to the project it joins

- **Status:** Accepted
- **Date:** 2026-12-25

## Context
A new template was an empty card, or a copy of one in the same project. A newcomer had to draw a whole frame before seeing a card, and nobody could take
a frame from one game to another. The lead asked for designed layouts to begin from, and to be able to save layouts of their own.

## Decision
- **A layout is a small project in one file** (`.hammock-layout`, a zip of the project folder's own files): one template and its back, with only the fields, swatches,
  paragraph styles, fonts and pictures they use. It is read by the project reader, with its migrations, so old layouts keep
  opening as the format moves on and there is no second format to look after. Everything read from one is checked as an untrusted
  file: names, sizes and the project's own rules.
- **Joining a project is a fitting, not a copy** (`LayoutFit`). Each field of the layout becomes a field of the project, a new one, or nothing; what depended on a
  field left out goes with its badge or folder. Hammock suggests the matches by name, then by common other words, and the person can change each. Swatches
  meet by name and keep the project's colour. Another card size scales the design evenly, and stretches only what reaches the edges.
  The result is one undo step and an ordinary template, with no link back to the layout.
- **The gallery shows the real result.** Each layout is fitted in a copy of the project and drawn with one of the person's cards by the same engine as export, so
  what the window shows is what Create gives. A card without art borrows the layout's sample picture, in the window only.
- **The person's own layouts are files in the settings folder**, beside their look recipes, the same for every project.
- **Hammock's five are designed in Hammock** (`layouts/project`, an ordinary project) and shipped as the same files as anyone's. The plan was to pack them during the build.
  Instead the packed files are committed (`layouts/packed`) and a test compares them with the project: packing needs the font reader, which only runs inside
  the app, and a build step would hide a mistake where a test shows it. `HAMMOCK_PACK_LAYOUTS=1` packs them again.

## Consequences
- The project format doesn't change: a project made from a layout is like any other.
- A change to a shipped layout changes nothing in projects already made with it.
- Symbols, keywords and text rules stay with the game, not the layout: two games rarely share them, and merging them by name could change the text of existing cards.
- The five add about 2.5 MB to the app. Their fonts are under the SIL Open Font License, which ships in `licenses/layout-fonts`.
- The migrations now have a second reader. The golden layouts in `layouts/packed` must be packed again only when a layout changes, not when the format does; leaving them
  old is a standing test that old layouts still open.
