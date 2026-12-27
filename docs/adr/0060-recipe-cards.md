# 0060. Every ready-made effect has a recipe card, in a deck a tool makes

- **Status:** Accepted
- **Date:** 2026-12-27

## Context
The ready-made effects were names in a list. The lead asked for a printable set of cards that shows what each does and how, "show, not tell"
([plan](../plans/nodes-materials.md)). More effects are coming, and a deck that lags behind the app is worse than none.

## Decision
- **The deck is an ordinary project** (`recipe-cards/project`), with one front and one back template a card and the effects as live looks. The step pictures on a back are the
  same drawing in small groups, each with the look stopped at one node. Nothing is a picture of Hammock's work; it is Hammock's work.
- **A tool in the repository makes it** (`tools/recipe-cards`, C#). It uses the app's own recipes, so a card can't drift from its effect, and it draws the illustrations in code,
  so they are Hammock's own. Identities in the files are counted, not random: making the deck twice gives the same files.
- **Tests keep it whole:** an effect without a card fails, as does a look that isn't the effect, a deck that isn't what the tool makes, or any preflight finding.
- **Help > Recipe Cards** writes a new copy into the folder projects go in and opens it in Design, without asking anything. The deck in the app can't be changed or lost.
- **App tests may refer to the tool**, to compare. Production code never does.

## Consequences
- The deck adds about 3.5 MB to the app and the repository, nearly all of it paths and nodes as text.
- Changing a ready-made effect means running the tool and looking at one card.
