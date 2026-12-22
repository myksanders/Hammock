# 0041. Print setups and card backs (format 13)

- **Status:** Accepted
- **Date:** 2026-12-23

## Context
Phase 4 prints a project's cards. Decision U asks for a full print setup, not shop presets: paper, margins, how
cards sit on the sheet, crop marks, bleed, backs, colour and which cards. Decision V wants home printing on US Letter
and A4 from the start; decision Y offers cards touching or with gaps; decision X makes a card's back a template's back
side, designed like the front. Both need a place in the project file (ADR 0012).

## Decision
- **A project keeps named print setups** in `project.json` (`printSetups`), in the order Print Setup lists them.
  Each holds the paper (or none, for a page per card), orientation, four margins, cards across and down (or as many as
  fit), touching or gaps with a gutter, the bleed (or each template's own), crop marks (length, offset from the trim,
  thickness), backs (none, following page, long or short edge flip, with an offset to correct a printer), the print
  profile's file name (decision W, or none for RGB), the picture resolution preflight expects, the sets, a card filter
  (the same conditions variant rules use), a number field giving copies, and whether the slug names the build.
  Every setting is written, so a file prints the same whatever later Hammocks choose as defaults.
- **Hammock's starting setups are built in, not written into projects:** Home US Letter, Home A4 (cards touching,
  5 mm margins, short marks that fit inside home printers' margins) and One card per page (each card on a page of its
  size and bleed, no marks: what most shops ask for). Every project offers them; copying one makes a setup of the
  project's own to change. They can't be changed themselves, so improving them in a later Hammock reaches everyone.
- **Profiles are files in the project's `profiles/` folder**, copied in when chosen and kept in snapshots like fonts
  and assets: the project prints the same on another computer. A setup names its profile by file name. ECI's licence
  allows exchanging their profiles; Hammock itself still ships none (ADR 0040).
- **A setup follows the project:** deleting a field takes it out of the setups' copies and filters, deleting a set out
  of their sets, renaming a choice renames it in their filters, as for variant rules.
- **A card's back is a template too** (`back` in a template's file): the front names the template that draws its
  back, with the same card's fields and rules. Several fronts can share one back (one back for the whole game is the
  usual case), or each card type can have its own. A back has the front's size, has no back itself, and isn't used as a
  set's front template; deleting it leaves its fronts without one. Making it a template means everything the Design
  tab does (layers, bindings, rules, symbols, guides) works on backs with no second set of tools.
- **Format 13**, with golden files and a migration from 12 that changes nothing but the number: a format 12 project
  has no setups and no backs.

## Consequences
- Print Setup (step 5) edits these setups; imposition (step 4) turns a setup and the cards into sheets.
- Templates used as backs are hidden where fronts are chosen; the Design tab reaches a back from its front.
- Starting setups' values are code: changing one changes what every project that hasn't copied it prints. That is
  wanted for fixes, and a reason to change them rarely.
