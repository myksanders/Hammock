# 0014. CSV import and export: previewed, matched, one undo step

- **Status:** Accepted (matching: decision B by the lead, 2026-12-17)
- **Date:** 2026-12-19

## Context
The lead keeps the game in a Google Sheet. Phase 1 must bring it in, take edits back out, and re-import
later without duplicating cards, all without leaving the app.

## Decision
**Reading** (`Hammock.Persistence.Csv`): RFC 4180 with spreadsheet leniency. UTF-8 (with or without BOM),
UTF-16, and a Latin-1 fallback for non-UTF-8 files (reported); comma, semicolon or tab detected from the header;
line breaks inside quoted cells kept as `\n`. Nothing is trimmed or interpreted at this level.

**Planning** (`Hammock.Services.Csv.ImportPlan`): an import is planned in full before anything changes, and the
preview shows the result: new, changed, unchanged, skipped (with the reason), cards missing from the file,
cells kept in another form, look-alike choice spellings, and rows with no card name.
- Columns named like an existing field go into it; others become new fields with a guessed type
  (`TypeGuess`), which the person can change. Headers are trimmed.
- Values are read in the person's language (numbers like "2,5"), with placeholders like "(x)" kept in number
  fields. Choice spellings that differ only in case become one choice; other look-alikes are merged only
  when the person accepts.
- **Matching (decision B):** by the `Hammock ID` column when present; otherwise by the name column (case
  ignored) within the target set. A name used by two cards makes the row ambiguous, and a card matched twice
  in one file is reported; neither is guessed.
- The file is the truth for the columns it maps: an empty cell clears the value. Fields the file doesn't map
  are untouched. Cards missing from the file are kept unless the person chooses to remove them.
- The whole import is one edit: one undo step.

**Exporting** (`CsvExport`): `Hammock ID` first, then the fields in order; UTF-8 with BOM (for Excel), CRLF,
values written as the import reads them, so export → import changes nothing (tested).

**Card order.** Card IDs are now strictly increasing within a run (`Uuid7`), so cards keep their creation
order, and an imported sheet keeps its row order.

## Consequences
- The `Hammock ID` header is a fixed English string: it must match whatever language the app is in.
- Exported cells starting with `=`, `+`, `-` or `@` are not escaped: a spreadsheet could read them as
  formulas. Escaping would corrupt values like "-1" or "+2 attack" on the way back; the data is the user's
  own, so round-tripping wins. Revisit if projects are ever shared with untrusted parties.
- Checked privately against the lead's real sheet (not committed): 115 cards in 11 fields, 2 blank rows
  skipped, 2 rows with only an art number flagged as nameless.
