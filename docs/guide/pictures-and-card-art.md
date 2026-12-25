# Pictures and card art

[← Hammock guide](README.md)

Hammock handles two kinds of picture differently:

- **Placed pictures** are the same on every card: frame pieces, icons, textures, logos. They're **copied into
  the project**, so the project carries them.
- **Card art** is different on every card: the illustrations. It's **linked** from a folder you keep
  wherever you like and never copied, so you can go on working on the art in Photoshop.

## Placing pictures and drawings

In Design, click **Place** in the tool strip (or press **Ctrl+Shift+P**) and choose one or more files.

- **PNG, JPEG, WebP, TIFF and Photoshop (PSD/PSB)** files are copied into the project's `assets/` folder and
  placed at their own print size: a 600 × 600 pixel picture saved at 300 ppi comes in 2 × 2 inches. A picture
  that doesn't say its resolution is taken as 300 ppi.
- **SVG** drawings (for example from Illustrator) become ordinary Hammock layers, grouped, with the layer
  names from the file, so you can edit their shapes and colours here. Clipping paths become clipping masks.
  Some things don't come in, and Hammock tells you which: live text (convert it to outlines before saving the
  SVG), pictures inside the drawing, opacity masks, blurs and shadows, and pattern fills.

### Editing a placed picture

Open the copy in the project's `assets/` folder in Photoshop, edit it and save: the cards update by
themselves. (Editing the original file you placed from doesn't change the project, because the project has
its own copy.)

### Good to know

- **Photoshop files** need **Maximize Compatibility** turned on when saving (Photoshop asks, or set it in
  Preferences → File Handling). Hammock reads the flattened picture, not the layers.
- **CMYK pictures** are turned into RGB as Hammock reads them, so their colours are approximate.
- Placing the same file twice doesn't make a second copy. A different file with the same name gets a number,
  such as `emblem (2).png`.
- Snapshots keep the project's pictures and fonts, and restoring one puts them back.

## Card art

### 1. Draw an art frame

In Design, use the **Card art frame** tool (**F**) to draw the box where each card's illustration goes. With
the frame selected, the **Card art** panel's **Fit** sets how art starts out in it:

- **Fill the frame**: the art covers the whole frame, cropping what spills over.
- **Fit inside the frame**: the whole picture shows, with space left over if the shapes differ.
- **By hand**: the art comes in at its own size, and you place it.

Use the art frame inside a clipping mask or a group like any other layer.

### 2. Tell Hammock where the art is

**Project → Card art…** (or the link button on the Card art panel) opens the Card art window.

![The Card art window](images/card-art-window.png)

- **Art folder**: **Choose folder…** and pick the folder your art is in.
- **File names**: how a card's file is named, with fields in braces, as in a text frame. For example:
  - `{CardArt}.png` if your sheet has a CardArt column with file names,
  - `{Name}.tif` to use the card's name,
  - `{Set}/{Name}` for one subfolder per set. Leave out the extension and Hammock finds any picture by that name.

Each card then finds its art by name.

### 3. Check every card's art

The Card art window lists every card with its file, its resolution, and one of:

| State | Meaning |
|---|---|
| Found | The file is there. |
| Changed | The file was saved again since you last looked. The cards already show the new version; **Accept changed art** stops flagging it. |
| Missing | The card points to a file that isn't there. On the card, the frame shows a placeholder with a dashed caution outline. |
| No art | No file names set, or the field the name comes from is empty on this card. |

The summary at the top counts each state. Tick **Only cards that need attention** to hide the rest.

For one card you can also:

- **Link to a file…**: use any file, chosen by hand, instead of the name pattern. A promo card's alternative
  art, say. Files inside the art folder are remembered relative to it, so if you move the whole folder and
  choose it again, these links follow.
- **Find by file name**: drop the hand-made link and go back to the pattern.
- **Fit to frame**: forget this card's own placement (below).

Hammock watches the art folder: art you save, add or remove shows at once.

### 4. Place each card's art

Illustrations differ, so each card's art can be positioned on its own:

- With **Direct selection** (**A**), drag the art inside its frame. Only the card you're previewing changes.
- In the Card art panel, type a **Scale %** for this card.
- Every change can be undone. **Fit to frame** returns the card to the frame's fit.

### Resolution

The Card art panel and the Card art window show each picture's **effective resolution**: its pixels over
the inches it really prints at in the frame, after your scaling. Below **250 ppi** it's flagged "Low
resolution for print: may print soft". Aim for 300.

### Pixel art

Select a picture or a card art frame and set **Scaling**, in Properties, to **Pixel art**. Its pixels then stay
crisp squares however far it is enlarged, on screen and in print, and it gets no low-resolution warning. **Smooth**, the usual
choice, is right for paintings and photos.

### Big files and snapshots

- Very large originals are shrunk once for the screen and the shrunk copies kept in the project's
  `.hammock/art-cache/` folder (at most 1 GB, oldest dropped first), so big files don't slow Hammock down.
  Export reads the originals themselves, at the size its resolution needs.
- Snapshots remember **links**, not the art files (those live outside the project). After restoring a
  snapshot, Hammock lists the cards whose linked art it can't find; choose the art folder again in
  Project → Card art… if it moved.
