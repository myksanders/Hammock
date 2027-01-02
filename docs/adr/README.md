# Architecture Decision Records

An ADR is a short note recording one significant decision: the **context**, the **decision**, and its
**consequences**. ADRs are never edited after acceptance; a new ADR supersedes an old one.
Copy [0000-template.md](0000-template.md) to add one.

| # | Decision | Status |
|---|---|---|
| [0001](0001-record-decisions.md) | Record architecture decisions | Accepted |
| [0002](0002-desktop-stack.md) | C# / .NET 10, Avalonia, SkiaSharp | Accepted |
| [0003](0003-compose-text-layout.md) | Compose text layout from proven parts (Avalonia's formatter) | Accepted |
| [0004](0004-free-with-donations.md) | Free with donations; permissive dependencies only | Accepted (licence TBD) |
| [0005](0005-rectangular-cards-first.md) | Rectangular cards only, until the core is excellent | Accepted |
| [0006](0006-one-skiasharp-version.md) | One SkiaSharp version, set by Avalonia | Accepted |
| [0007](0007-own-print-pdf-writer.md) | Own PDF/X-4 writer + LittleCMS colour management | Accepted (passes Acrobat PDF/X-4 Preflight) |
| [0008](0008-immutable-document-and-undo.md) | Immutable project tree; undo restores earlier versions | Accepted |
| [0009](0009-canvas-draws-cached-thumbnails.md) | Canvas draws cached multi-resolution thumbnails, rendered in the background | Accepted |
| [0010](0010-layered-projects.md) | One project per layer; dependency rules checked by tests | Accepted |
| [0011](0011-lengths-in-emu.md) | Lengths are whole numbers of EMUs (exact mm/pt/in) | Accepted |
| [0012](0012-project-format-v1.md) | Project format v1: stable JSON files, versioned, saved atomically | Accepted |
| [0013](0013-autosave.md) | Autosave; snapshots are the deliberate checkpoints | Accepted |
| [0014](0014-csv-import-export.md) | CSV import and export: previewed, matched, one undo step | Accepted |
| [0015](0015-snapshots-with-libgit2.md) | Snapshots are git commits, made with LibGit2Sharp; LFS deferred | Accepted |
| [0016](0016-look-and-feel.md) | Look and feel: one dark theme, open fonts and icons, panels with cut corners | Accepted |
| [0017](0017-template-model.md) | Template model: a tree of layers, field text, variant rules; project format 2 | Accepted |
| [0018](0018-evaluation-and-rendering.md) | Evaluation and rendering: a pure display list, drawn by Skia, checked with golden images | Accepted |
| [0019](0019-swatches-and-drawing.md) | Swatches shared by templates (project format 3); path editing, paint and clipping masks | Accepted |
| [0020](0020-user-preferences.md) | User preferences live outside projects (artboard style and colour first) | Accepted |
| [0021](0021-fonts-and-text-frames.md) | Fonts and plain text frames: a text layer that hands out outlines (project format 4) | Accepted |
| [0022](0022-project-graphics.md) | Project graphics: assets kept in the project, pictures read by Hammock.Imaging, SVG as layers | Accepted |
| [0023](0023-card-art-links.md) | Card art links: one art folder and a name pattern, links by hand, placement per card; project format 5 | Accepted |
| [0024](0024-in-app-updates.md) | In-app updates with Velopack, fed from GitHub releases | Accepted |
| [0025](0025-bindings-and-rules-editor.md) | Bindings: layer properties from card fields (project format 6); the variant rules editor; field uses | Accepted |
| [0026](0026-set-gallery-and-png-export.md) | The set gallery beside the grid; exporting a set as PNG files | Accepted |
| [0027](0027-designer-ui-point-release.md) | The designer's controls: number boxes, colour picker, card data where the property lives, layer folders, Show only when (format 7) | Accepted |
| [0028](0028-rich-text-runs-and-markdown.md) | Rich text: runs of emphasis, read from Markdown in card data | Accepted |
| [0029](0029-paragraphs-and-paragraph-styles.md) | Paragraphs in a text frame, paragraph styles, and how a frame fits them (format 8) | Accepted |
| [0030](0030-symbols-in-text.md) | Symbols in card text (format 9) | Accepted |
| [0031](0031-keywords-and-reminder-text.md) | Keywords and reminder text, character styles (format 10) | Accepted |
| [0032](0032-text-rules.md) | Text rules: patterns that style words (format 10) | Accepted |
| [0033](0033-editing-text-on-the-card-and-overset-checks.md) | Editing text on the card, and checking every card for text that doesn't fit | Accepted |
| [0034](0034-find-and-replace.md) | Find and Replace in card text | Accepted |
| [0035](0035-paragraphs-and-bullets-in-card-text.md) | Paragraphs and bullets in card text (format 11) | Accepted |
| [0036](0036-ruler-guides.md) | Ruler guides (format 12) | Accepted |
| [0037](0037-gradients-on-the-canvas.md) | Gradients on the canvas, and gradient midpoints (format 12) | Accepted |
| [0038](0038-editing-symbols-in-place.md) | Editing symbols in place | Accepted |
| [0039](0039-the-print-project.md) | The print backend is a project on Rendering | Accepted |
| [0040](0040-print-profiles-and-littlecms.md) | Print profiles are the user's own file; LittleCMS is built from source | Accepted |
| [0041](0041-print-setups-and-card-backs.md) | Print setups and card backs (format 13) | Accepted |
| [0042](0042-imposition.md) | Imposition: laying cards out on sheets | Accepted |
| [0043](0043-soft-proofing.md) | Soft-proofing by the PDF's own rules | Accepted |
| [0044](0044-look-graphs.md) | Look graphs: node-based effects per layer (format 14) | Accepted |
| [0045](0045-look-recipes.md) | Look recipes: keeping and sharing node groups | Accepted |
| [0046](0046-drawing-and-printing-looks.md) | Drawing and printing looks | Accepted |
| [0047](0047-the-look-pipeline-and-catalogue.md) | The look pipeline and the node catalogue (format 15) | Accepted |
| [0048](0048-ready-made-effects.md) | Ready-made effects, group settings and precise pictures between nodes | Accepted |
| [0049](0049-looks-in-print-and-preflight.md) | Looks in print: drawn once, bounded in size, checked by preflight | Accepted |
| [0050](0050-live-looks-and-a-node-panel-that-helps.md) | Live looks, and a node panel that helps | Accepted |
| [0051](0051-outlines-blending-and-pixel-art.md) | Outlines around text, blend modes proofed ink by ink, and pixel art (format 16) | Accepted |
| [0052](0052-the-pen-as-illustrators.md) | The pen, as Illustrator's: shapes become paths when edited, and Delete opens a path | Accepted |
| [0053](0053-the-guide-in-the-app.md) | The guide in the app: the pages of docs/guide, opened by Help and F1 | Accepted |
| [0054](0054-a-template-for-each-kind-of-card.md) | A template for each kind of card: rules as a table, copies, Design follows the card, sideways cards turned in print | Accepted |
| [0055](0055-symmetrical-paths.md) | Symmetrical paths: one side is kept, the other worked out (format 17); reflecting | Accepted |
| [0056](0056-starting-layouts.md) | Starting layouts: a one-template project in a file, fitted to the project it joins | Accepted |
| [0057](0057-a-first-run-that-ends-in-cards.md) | New Project leads to a set of cards, from a draft that isn't saved until the end | Accepted |
| [0058](0058-ink-limit-and-us-poker.md) | A print setup knows its shop's ink limit (format 18); US poker has its own bleed | Accepted |
| [0059](0059-rows-of-colours-and-pictures-in-looks.md) | Looks hold rows of colours and the project's pictures (format 19, recipe format 3) | Accepted |
| [0060](0060-recipe-cards.md) | Every ready-made effect has a recipe card, in a deck a tool makes | Accepted |
| [0061](0061-points-in-looks.md) | Points and copies in looks: where things go is a description, worked out when drawn | Accepted |
| [0062](0062-finishes-beside-the-colour.md) | Finishes: foil, gloss and height beside a card's colours, worked out from the same steps (format 20) | Accepted |
| [0063](0063-cards-for-3d.md) | Cards for 3D: maps and glTF, written by Hammock | Accepted |
| [0064](0064-a-card-in-3d-without-an-engine.md) | A card in 3D without a 3D engine: one shader in Skia | Accepted |
| [0065](0065-a-card-size-changes-the-cards.md) | A new card size changes the cards, and a template may have its own | Accepted |
