# 0023. Card art links: one art folder and a name pattern, links by hand, placement per card; project format 5

- **Status:** Accepted
- **Date:** 2026-12-20

## Context
Card art is each card's main illustration: large (300 ppi originals), hundreds of them, kept by the lead in their
own folders. Decision E says it stays there and is linked, not copied; decision H says snapshots keep the links,
never the art. Step 7 of Phase 2 has to find each card's art, say plainly when it can't, show how sharp it will
print, keep the canvas quick with large files, and let each card's art be moved and scaled in its frame. The lead
chose (2026-12-20) that placement belongs to each card, with the template's frame setting the default.

## Decision
**Where art is found.** `Project.Art` (`ArtSource`) holds one **art folder** (a full path on this computer) and a
**file name pattern** of fixed words and fields, typed like a text frame's words: `{CardArt}.png`,
`{Set}/{Name}.tif`. A pattern without a picture extension finds the first kind of picture that exists, in the
order of `ProjectFormat.AssetFileExtensions`. Field values read as they do on the card. A name that would leave the
folder (`..`, a drive, a backslash or colon) is refused, not followed.

**Links by hand.** A card's own `CardArt` can link a file chosen by hand. Inside the art folder it is kept relative
to it (`"file": "promos/dragon.png"`), so choosing the folder again after the art moves relinks these cards too;
anywhere else it is kept as a full path (`"path"`). Linking by hand resets the card's placement (it was made for
the old picture); "Find by file name" drops the link.

**Placement per card.** The art frame's fit (fill, fit, by hand) applies to every card. A card may have its own
placement (`ArtCrop`: offset from the frame's top-left and scale, 1 = the art's own size at its resolution), which
wins over the frame's in every frame showing that card's art. The Direct Selection tool (A) drags the art inside
its frame, as in InDesign; the Card art panel sets its scale. Both are card edits, undone like any other.
`PicturePlacement` (Evaluation) is the one geometry the screen, export and the effective resolution share.

**Format 5.** `project.json` gains `"art": {"folder", "pattern"}` and card files `"art": {"file" | "path",
"offset", "scale"}`, each left out when unused. Format 4 projects have no art links, which is what the absence
means, so the migration only raises the version. Validation refuses patterns naming missing fields, unusable
relative links and non-positive scales; deleting a field the pattern uses is refused, as for text frames.

**States.** `ArtReport` (Services) gives each card one of: found, changed since last seen, missing (linked but not
there), or no art (no pattern, or a field the pattern needs is empty). "Last seen" (size and time saved) is kept in
`.hammock/art-seen.json`: it belongs to this computer, not the project, so it never goes in a snapshot; a file seen
for the first time counts as seen. "Accept changed art" clears the flag; the cards draw the new art either way.

**Effective resolution.** Pixels over printed inches in the frame, including the frame's own and its groups'
scaling. Below **250 ppi** it is flagged (300 is the usual target; under 250 softness starts to show). A fixed
threshold for now; it can become a setting if the lead's printer asks for another.

**Big files.** Art is decoded in the background at the size the screen needs (as project pictures, ADR 0022) and
the shrunk copies are kept as PNG in `.hammock/art-cache/` (`ShrunkPictures`, in Hammock.Imaging), named by a hash
of the original's path, size, save time and the size asked for, so a changed original is never served stale. The
cache keeps at most 1 GB, dropping the copies used longest ago. The art folder is watched: art saved again,
added or removed shows at once.

**The Card art window** (Project → Card art…, also from the Card art panel) is the links panel: folder and
pattern, every card's file, state and resolution, a filter for cards that need attention, and link by hand, find
by name, fit to frame and accept changes.

**Snapshots** keep the links (they are model files). After a restore, Hammock names the linked art it can't find
there; those cards show a placeholder with the dashed caution outline.

## Alternatives considered
- **A pattern per set or per template.** One per project is what decision E describes and what a lead with one art
  folder needs; a field in the pattern (`{Set}/…`) covers sets kept in subfolders.
- **Placement in the template only.** Rejected by the lead: illustrations differ, so one placement rarely suits all.
- **"Last seen" in the project.** It would change the project (and its snapshots) just by looking at the art, and
  mean nothing on another computer.
- **Watching files linked outside the art folder.** Each would need its own watcher; they are rare exceptions, and
  are checked whenever the Card art window opens.

## Consequences
- Paths differ between computers: moving a project to another computer means choosing the art folder once there.
- A card's placement is in points from the frame's corner, so replacing its art with a file of another resolution
  shifts it; "Fit to frame" starts again.
- Art linked by hand outside the art folder isn't watched while the project is open.
- Step 9's gallery draws art through the same cache, and step 10's demo links art by pattern and by hand.
