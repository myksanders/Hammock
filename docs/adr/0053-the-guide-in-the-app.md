# 0053. The guide in the app

- **Status:** Accepted
- **Date:** 2026-12-25

## Context
The user guide lived only on GitHub, and Help offered nothing but a check for updates. The lead asked for the documentation in
the Help menu, kept up to date with the features.

## Decision
- **One guide, in `docs/guide`.** The Markdown files GitHub shows are built into the app, so the two can't differ and Help works
  without the internet. The table on the first page says which pages there are and in what order.
- **Hammock draws the pages itself**, in its own theme. Markdig, already used for card text (ADR 0028), reads the Markdown in
  `Hammock.Services.Help`, and the app turns the result into controls. A web view would add a browser to every download.
- **The reader accepts only what it can show.** Links out of the guide, HTML and unknown blocks are errors. Tests read every page and
  check every link, heading and picture, so a mistake stops the build and never reaches a reader.
- **F1 opens the guide at whatever the pointer is on**, as in Blender. A panel or window names its place with `c:Help.Topic`. The
  canvas's place follows the tool in hand. Without a topic under the pointer, the keyboard's place counts, then the window's.
- **The guide is a window beside the work, not a dialog**, so its steps can be followed while it is open.

## Consequences
- The guide's pictures add about 1 MB to the app.
- Each version's guide describes that version, not the newest.
- The guide is in English only; translating it means a folder of pages per language.
- Every change that alters what people see or do updates the guide and `whats-new.md` in the same branch.
