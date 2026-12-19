# 0016. Look and feel: one dark theme, open fonts and icons, panels with cut corners

- **Status:** Accepted (direction from the lead, 2026-12-19; the lead judges the result)
- **Date:** 2026-12-19

## Context
Phase 2 adds many panels: a canvas, layers, properties, later a library. If each arrives in the default
Fluent look and is restyled afterwards, every panel is built twice. The lead pointed to an app whose look
they love (DATABOi, by a friend, Andreas) and described it from a screenshot:
- mode tabs across the top;
- a vertical toolbar at the left;
- a layers panel, a canvas with a dot grid and labelled artboards;
- properties and alignment at the right;
- a tabbed library at the bottom;
- small colour highlights for what is active.

Hammock borrows that feel: layout, spacing, colour and the kind of type. It doesn't copy files, the logo
or the icons, unless Andreas agrees.

## Decision
- **One dark theme.** The app always uses Avalonia's Fluent controls in their dark variant, recoloured from
  one palette (`src/Hammock.App/Theme/Palette.axaml`):
  - near-black window (#050506) and dark panels (#0F1013);
  - raised fields (#14161A), hairline borders (#2A2E35), three text strengths;
  - **one accent, lime (#B6F22E)**, used only for what is active or selected.

  Views use the palette's keys, never colour values. A light theme can come later as a second palette.
- **Type.** Two families, both under the SIL Open Font License and built into the app (`Assets/Fonts`):
  - **IBM Plex Mono** for all text;
  - **Chakra Petch**, a squared display face, for titles, mode tabs and the wordmark.

  Titles are shown in capitals with a little letter spacing. The capitals come from the `Caps` converter,
  in the current language, so resource strings stay in normal case for translators.
- **Icons.** Outline icons from **Tabler Icons** (MIT). Only the icons Hammock uses are copied into the app,
  by `tools/make-icons.py`, as geometries the `Icon` control strokes in the colour of the text around it.
  An icon can't drift from its label's state: dim, highlighted and disabled all follow.
- **Panels.** Each panel is a `HammockPanel`:
  - a frame with its top-right and bottom-left corners cut at 45° (`ChamferBorder`);
  - a title tab with a short lime bar under it;
  - a divider, then the content.
- **The window.** Hammock draws its own top bar in the window's title area. It holds:
  - the wordmark and the menus;
  - the mode tabs (only CARDS for now; TEMPLATES arrives with the canvas in Phase 2);
  - the project's name, and snapshot buttons.

  The system still draws the window buttons (close, maximise, minimise), and the top bar leaves room for
  them: at the right on Windows and Linux, at the left on macOS. Where a system can't put content under its
  title bar, it shows its own title bar above Hammock's, and nothing breaks.
- **Licences.** The fonts' and icons' licence texts ship with the app in `licenses/`, and a test checks they
  are there.

## Consequences
- New panels in Phase 2 are built in this style from the start: a `HammockPanel`, palette keys, `Icon`s.
- Fonts are bundled, so the app looks the same on every computer. They add about 1 MB.
- Monospaced text is wider than proportional text. Long card text in the grid is cut off sooner, and the
  detail panel shows it in full.
- Adding an icon means editing the list in `tools/make-icons.py` and running it. That's a deliberate
  small step: it keeps the set small and the licence clear.
- The left toolbar, the dot-grid canvas and the bottom library aren't built yet. They arrive with the
  features that need them (the canvas in Phase 2; the node library in Phase 5), so no empty panels are shown.
