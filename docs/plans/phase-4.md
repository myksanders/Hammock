# Phase 4 plan — Print

> Status: **agreed**, 2026-12-22; decisions U and V below were made by the project lead. The questions under
> "Still to decide" come back to the lead when the work reaches them. Builds on ADR 0007 (Hammock's own PDF/X-4 writer, with LittleCMS) and its spike
> (`spikes/PrintPdf`), and on the PNG export of Phase 2.

## Goal
Send a set to any printer. Phase 4 turns cards into print-ready files:
- **Print Setup:** a full, saved description of how a set goes to paper (page size, cards per sheet, gutters,
  bleed, crop marks, backs, colour), built by the user, not chosen from a fixed list of shops;
- **print PDF:** PDF/X-4, in CMYK or RGB, vectors kept as vectors, fonts embedded or outlined;
- **preflight:** problems found before the file is made, not at the print shop;
- **soft-proofing:** the canvas shows roughly how the colours will print;
- **playtest builds:** a named, kept version of the set, exported in one step.

**Exit (from the roadmap):** a full set printed by a real print shop, and as home print-and-play.

What "done" looks like to the lead, concretely:
1. Open **File > Print Setup**, pick "Home: US Letter" or "Home: A4", and see the sheets laid out as they'll print:
   nine poker cards a page, crop marks, a small gap between cards. Export a PDF and print it at home.
2. Make a new setup for a shop: one card per page with 3 mm bleed, or sheets of 3 × 6 cards on SRA3 with 5 mm
   gutters and crop marks. Every number can be typed.
3. Card backs come out on the following page, lined up for double-sided printing (long or short edge).
4. A CMYK swatch prints with exactly its numbers; pure black is 100% K.
5. Before export, a Preflight panel lists what's wrong: a missing font, a picture under 300 dpi at its printed
   size, text that doesn't fit, a symbol name nobody has. Each line jumps to the card.
6. Turn on **soft proof** and the canvas shows the colours as the chosen print profile will make them.
7. **Make playtest build** keeps the set as it is now under a name ("Playtest 3") and exports it.

## Decisions by the lead (2026-12-22)
- **U. A full print setup, not shop presets.** The user sets page size, crop marks, bleed, gutters and the rest.
  Hammock ships a few starting setups; any of them can be copied and changed.
- **V. Home print-and-play on both US Letter and A4** from the start.
- **W. The user chooses the CMYK profile file** (their print shop's, or one of ECI's free ones) and Hammock embeds
  it in the PDF. Hammock ships no CMYK profile: ECI's may be used and embedded but not redistributed (ADR 0040).
- **X. Card backs are a template's back side**, designed on the canvas like the front, with fields and rules; each
  card type can have its own. (2026-12-23)
- **Y. Home sheets offer both layouts**: cards touching with shared cuts, or small gaps with each card's bleed. The
  home setups start with cards touching (widest margins, safe on Letter); one choice switches. (2026-12-23)
- **Z. The Print Setup window has the sheet preview on the left and the settings on the right.** (2026-12-23)
- Overnight, the milestone pull request is merged once CI passes on every platform, as usual. (2026-12-23)

## Still to decide (the lead's, before or during the work)
- Which **print shop** the exit test uses. Any will do: the setup is flexible (decision U).

## Out of scope for Phase 4
- Special finishes and spot plates (foil, spot UV, white ink): Phase 7. The PDF writer leaves room for them.
- Tabletop Simulator and other digital exports: Phase 6.
- Printing straight to a printer from Hammock: the PDF is the hand-off; any PDF reader prints it.

## How the work is split
Each step is tested on its own; anything drawn has golden images, and PDFs are checked by the plate checks of
the spike, in CI. Pull requests at natural milestones.

### 1. The print backend, from spike to product ✅
- A `Hammock.Print` project (beside Rendering, per ADR 0010) turns the display list into PDF/X-4, growing the
  spike's writer: paths, gradients, pictures (with their resolution kept), opacity, clipping, outlined text.
- LittleCMS through Hammock's thin binding; its native libraries packaged for Windows, macOS and Linux.
- Colours keep their space: CMYK swatches pass through untouched; RGB goes through the output profile.
- Golden PDFs: plates compared by the spike's checker; Acrobat Preflight before the release (ADR 0007).

*Done (ADR 0039): `Hammock.Print`, on Rendering, prints a card per page with its trim and bleed boxes, everything a
card can show in vectors, and is checked against the screen by turning the PDF back into pixels. LittleCMS, the
output profile and the plate checks moved to step 2, where the colour work is: they belong with the profiles.*

### 2. Colour profiles ✅
- Which CMYK profiles Hammock may ship (ADR 0004: permissive only; the Linux GPL ones used in testing can't
  ship). Researched first; an ADR records the answer. A user can always add a profile their printer gives them.
- RGB output (sRGB) for home printing and shops that ask for it.

*Done (ADR 0040, decision W): no CMYK profile can be shipped, so the user picks the file. `Hammock.ColourManagement`
binds LittleCMS 2.20, built from its source on each system by `tools/build-lcms.sh`. With a profile, the PDF is
PDF/X-4 in CMYK: typed CMYK untouched, RGB relative colorimetric with black point compensation, pictures perceptual,
pure black as black ink alone printing over what's beneath, the profile embedded as the output intent. Without one, an
RGB PDF for home printers. Plate checks split the PDF into its inks with Ghostscript in CI. Choosing the file is part
of Print Setup (steps 3 and 5).*

### 3. Print Setup: the model ✅
- A project holds named **print setups**: page size and orientation, margins, cards across and down (or "fit as
  many as possible"), gutters, bleed (the template's, or another), crop marks (length, offset, line weight),
  backs (none, following page, long or short edge flip, with an offset to correct a printer's drift), colour
  (CMYK profile or RGB), picture resolution, and which cards (all, a filter, copies per card from a field).
- Starting setups: Home US Letter, Home A4, One card per page. Copies can be changed.
- A file format change: new format number, migration and golden files (ADR 0012).

*Done (ADR 0041): format 13 holds the project's own setups beside Hammock's three built-in starting ones, which are
copied to be changed. Profiles are copied into the project's `profiles/` folder. Card backs' place in the file came in
the same format: a template names the template that draws its back.*

### 3b. Card backs (decision X) ✅
- A template gains an optional back: its own layers, drawn with the card's fields and rules, edited on the canvas
  with a Front / Back switch. Templates without one print no back.
- A file format change (new format number, migration, golden files); an ADR records it.
- Backs appear in PNG export as a second picture per card when asked.

*Done (ADR 0041): a back is a template the front names, reached in the Design tab by Front / Back under the
templates list, and chosen in the Back list (none, new, or shared with another template). PNG export can write
each card's back beside its front.*

### 4. Imposition ✅
- Cards laid out on sheets from a setup: rows, columns, gutters, centring, crop marks at every cut, backs
  mirrored for duplex. Bleed between cards when gutters allow it, cut lines when not.
- Golden images of sheets; the PDF and a PNG preview come from the same layout.

*Done (ADR 0042): `Imposer` lays out sheets; the PDF and the preview both draw them, and a test compares the two.
Crop marks never fall on the bleed; backs follow each sheet, mirrored for the way the paper turns; a slug line goes
under the cards where there's room.*

### 5. The Print Setup window and export ✅
- **File > Print Setup**: settings beside a live preview of the sheets, paging through them.
- **File > Export PDF** uses a setup; progress and cancel as PNG export has them.

*Done: the Print Setup window (preview left, settings right, decision Z), Ctrl+P, File > Export PDF. The preview and
the PDF are drawn from the same `PrintPages`. A setup's card filter (`Only`) became editable with step 6.*

### 6. Preflight ✅
- A panel listing problems for the chosen setup: missing fonts, pictures under the setup's resolution, overset
  text, unknown symbols, text or art crossing the safe area, RGB pictures in a CMYK job (a note, not an error).
- Each line jumps to the card and layer. Export warns when there are problems and lets the user go on.

*Done: preflight runs in Print Setup whenever the setup changes; template problems are listed once with a card
count, a card's own problems per card. "Art crossing the safe area" became "an art frame ending between the safe
area and the trim": full-bleed art crosses the safe area on purpose. A setup's card filter is now editable there too
(Only cards where…, in the Show only when window).*

### 7. Soft-proofing ✅
- **View > Soft Proof**: the canvas and thumbnails drawn through the setup's profile, as Illustrator's Proof
  Colors does. Out-of-gamut warning as a later option.

*Done (ADR 0043): View > Proof Colours lists Off and the project's profiles (profiles belong to the project, not to
one setup, so any can be chosen); colours and pictures are proofed by the PDF's own rules; a label by the project's
name shows while proofing. The out-of-gamut warning stays a later option.*

### 8. Playtest builds ✅
- **Make playtest build**: a named snapshot of the set (snapshots exist since Phase 1) plus an export with a
  chosen setup, the build's name and date printed in the slug area if wanted.

*Done: Playtest build… in Print Setup, beside Export PDF, with the setup chosen there. The snapshot is of the whole
project (snapshots always are), named for the build; the slug line shows the build's name in place of the setup's,
when the setup prints a slug. With nothing changed since the last snapshot, the build matches that one.*

### 9. The exit test
- A full set printed by a real shop from a Hammock PDF, and printed at home on Letter or A4.
  Planned in [print-test.md](print-test.md).
