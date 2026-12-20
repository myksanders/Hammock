# 0020. User preferences live outside projects

- **Status:** Accepted
- **Date:** 2026-12-20

## Context
Some choices are about how Hammock looks while the lead works, not about the cards: the first one is how
the design canvas shows the card's sheet. It used to be white paper, which glares against the dark theme
(ADR 0016); the lead asked for an outline in the accent colour, with both style and colour adjustable.
Such a choice must not travel with a project, appear in snapshots or be undone, and must never change
what prints.

## Decision
**Preferences belong to the person, not the project.** `UserPreferences` (Services) is a small record kept
by `PreferencesStore` in `preferences.json` in Hammock's settings folder, beside the recent-projects list.
The first preferences:
- **Artboard:** outline only (the default) or filled;
- **Artboard colour:** the theme's accent (the default) or a colour of the person's own, written `#RRGGBB`.
  It is a screen colour, not a document colour, so it is never CMYK or a swatch.

A missing or damaged file, or a value that doesn't read, means the default; failing to save is silent.
Changes apply at once and are not undoable, like preferences in Adobe's apps. They are set in
**Edit → Preferences…** (Ctrl+K). The design canvas takes them as plain properties; the thumbnails, the
card gallery and the PDF never see them.

## Consequences
- New preferences are fields on one record with a default, so old files keep reading.
- Tests pass no file and get preferences kept in memory.
- The settings folder now holds data worth keeping; it still holds nothing a project needs.
