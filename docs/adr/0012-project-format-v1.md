# 0012. Project format v1: a folder of stable JSON files, versioned, saved atomically

- **Status:** Accepted
- **Date:** 2026-12-19

## Context
A project must survive years of edits, every future Hammock version, snapshots in git (step 8, ADR 0014),
and crashes. Architecture §8 sketched a folder of JSON files with one file per card. Step 4 of Phase 1
fixes the details.

## Decision
**Layout.**
```
project.json      {"format": 1, "name", "sets": [{"id", "name", "cardWidth": "63mm", "cardHeight": "88mm"}]}
schema.json       {"format": 1, "fields": [{"id", "name", "type", "choices"?}]}
cards/<id>.json   {"format": 1, "id", "set", "values": {"<field id>": value}}
.gitignore        ignores .hammock/
.hammock/         working files: save journal, backups. Never in a snapshot.
```
- Sets live in `project.json` (a short ordered list) rather than the `sets/` folder sketched in architecture
  §8; a set becomes its own file if it ever grows set-level content.
- Card values are keyed by **field ID**, so renaming a field changes one line in `schema.json`, not every
  card file. Values are written in field-ID order, so reordering fields doesn't touch card files either.
- Values take their natural JSON form: text and choices as strings, numbers as JSON numbers with their
  written digits kept (`1.50` stays `1.50`), a number field's placeholder like `"(x)"` as a string,
  multi-choice as a list, yes/no as `true`/`false`. The schema says how to read each one.
- Lengths are written in exact millimetres (`LengthText.FormatExact`, ADR 0011).

**Stable bytes.** UTF-8 without BOM, two-space indent, `\n` line endings, final newline, keys in a fixed order,
non-ASCII letters written as themselves. Saving the same project always writes the same bytes, so a
snapshot shows only real changes. `TestData/format-v1` holds a golden project: if the written bytes ever
change, a test fails.

**Versions and migrations.** Every file carries `"format"`. A folder must be in one version throughout.
Opening an older project runs `Migration`s in memory (on parsed JSON, one version step at a time); the files
are rewritten in the new format only at the next save, after the old files are copied to
`.hammock/backups/format-<n>-<time>/`. A project from a newer Hammock is refused, never guessed at.
Changing what Hammock writes requires a new format number and a migration. (Format 2 adds templates:
ADR 0017.)

**Atomic saves.** A save writes every changed file beside its target (`*.hammock-new`), flushes them to
disk, writes a journal listing the swaps, then swaps them in and deletes the journal. Opening a project
first finishes a journalled save or discards an unjournalled one, so after any crash the folder is wholly
the old version or wholly the new one. A journal can only name paths inside the project.

**Incremental saves.** Only files that differ from the last saved version are written; unchanged cards are
the same objects in both versions (ADR 0008), so finding them is cheap.

**Errors.** Opening never throws anything but `ProjectLoadException`, which names the problem (not found,
not a project, newer format, unreadable, corrupt, breaks the rules) and the file, so the app can explain
it in the user's language. A refused folder is never modified.

## Consequences
- 10,000 cards: opening takes about 0.25 s, saving one changed card about 30 ms, writing a new project
  about 1.6 s (each file is flushed to disk).
- One file per card means thousands of small files. Git and every file system handle this well, and it
  keeps collaboration conflicts to single cards.
- Field IDs in card files are opaque to someone reading raw JSON; the app shows history by field name.
- Emoji and other characters outside the Basic Multilingual Plane are written as `\uD83D\uDDE1` escapes
  (System.Text.Json's choice). That is valid and stable, just less readable in raw files.
