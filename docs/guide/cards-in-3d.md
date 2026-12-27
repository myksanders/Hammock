# Cards in 3D

[← Hammock guide](README.md)

> **In a hurry?** Select a card and press **Ctrl+3**. Drag it.

![The Card in 3D window: a snow globe with holographic stars before a grey wall, with buttons for the light underneath](images/card-in-3d.png)

## A card in your hand

**View > Card in 3D** (Ctrl+3) shows the card you're on as a real one, with the project's [foil](finishes.md#the-projects-foil), its gloss, and its raised parts standing up.
**View in 3D** in the window of a card shown large does the same.

- **Drag** to turn it. Let go while moving and it glides on a little.
- **Double-click** to turn it over.
- **Scroll** to zoom in on what the pointer is on.
- **Drag with the right button** to move the light. Slowly, over foil, is the best way to see what it does.
- **Sway** rocks the card when you leave it alone.
- The two buttons on the right turn it over, and put the card and the light back.

It can stay open beside Hammock's window. It follows you to the next card, and shows changes as you make them.

![The same card in the three lightings: before a studio's grey wall, on a pale desk in window light, and over a dark table with one lamp](images/card-in-3d-lights.png)

*Studio, Window and Lamp. Holographic foil has other colours in each, as the light comes from somewhere else.*

- **Studio**: a large soft light. The clearest view of a card.
- **Window**: daylight. The most like holding it at home.
- **Lamp**: one warm lamp in the dark. The most dramatic, and hard on foil.

> **Does it tip the wrong way for you?** When you drag down, the card's face looks down. **Edit > Preferences** has **Drag up and down** to turn that round.

> **Too thick, or the corners too sharp?** Both are set in **File > Export for 3D…**. How high raised parts stand is in the [Finish panel](finishes.md#the-projects-foil).

## Saving a picture

**Picture…** saves the card as you hold it. In the window that opens you can still turn, zoom and light it: what you see is what is saved.

- **Shape** and **Longest side**: for a post, a banner or a phone, up to 3,840 pixels, which is 4K.
- **Background**: the scene, or see-through with or without the shadow, to lay over your own background in Photoshop.

## Saving a turning card

![Saving a turning card: the card going round in the lamp light, and choices for its movement, length, shape and size](images/save-turning-card.png)

**Turning card…** saves it moving, and the end runs into the beginning without a jump.

- **Movement**: all the way round, or swaying about the way you hold it now. Swaying keeps the front in view, so it is the one for showing foil.
- **Save as**: a GIF plays by itself almost anywhere. **Pictures for a video program** makes a folder of numbered pictures, for After Effects, Premiere or DaVinci Resolve. They
  have every colour, and can be see-through.
- A GIF has 256 colours a picture, so soft light in it is slightly grainy. At 640 pixels it takes 5 to 10 MB. If that is too much for where it goes, make it smaller or shorter.

## Export for 3D

> **In a hurry?** Select a card, choose **File > Export for 3D…**, pick a folder and press **Export**. Open the `.glb` file in Blender and render.

![Three cards standing on a dark table: a rose window with gold foil lead, a snow globe with holographic stars and a tortoise with a raised shell](images/cards-in-3d.png)

*Three [recipe cards](looks-and-nodes.md#the-recipe-cards), exported from Hammock and rendered in Blender with a few lamps. The project's foil was gold for the first and holographic
sparkle for the second, and the shell stands 0.7 mm high.*

**File > Export for 3D…** writes cards for Blender and other 3D programs, with their [foil, gloss and height](finishes.md).

![The Export for 3D window](images/export-3d.png)

- **Cards**: the ones selected in Cards, or the whole set.
- **Folder** and **File names**: where the files go, and what they are called. Files with the same names already there are **replaced**.
- **Resolution (ppi)**: 600 to start, which holds up when a card fills the picture. Take 1,200, the most it can do, for close-ups, or 300 for a card that is one of many.
- **The card**: how round its corners are cut and how thick it is. Hammock remembers both for the project.
- **Card backs too**: shown when the cards have a back.

There are two things it can write, and it starts with both.

### A 3D object for each card

`Goblin.glb` is the card as an object, ready to render:

- It is at its **real size**, standing upright, with rounded corners and its thickness.
- It has three materials: front, back and edge. Foil is metal, gloss is a clear coat, and raised parts catch the light as real embossing does.
- A `.glb` file opens in Blender (**File > Import > glTF 2.0**), and most other 3D programs and game engines read it too.

> **A card is small.** In a new Blender scene it is a speck beside the cube. Select it and press **.** on the number pad to go to it. If it disappears when you come close,
> lower **Clip Start** in the view's settings, and in the camera's.

### A folder of maps for each card

For a material of your own, the folder `Goblin` holds the pictures it's made of, for the front and the back:

| File ends in | What it is | Colour space in your program |
|---|---|---|
| `BaseColor` | The ink, without any light. Over gold or coloured foil it has the metal's colour | sRGB |
| `Metallic` | Foil: white is metal | Non-colour |
| `Roughness` | How dull it is. Paper is middling, foil smoother, and gloss smoothest | Non-colour |
| `Height` | What stands up, in 16 bits so slopes don't show as stairs | Non-colour |
| `NormalGL` or `NormalDX` | Which way each point faces: the slopes of the height | Non-colour |
| `Clearcoat` | Gloss alone, for a material that has a clear coat | Non-colour |
| `Opacity` | White on the card, black outside its round corners | Non-colour |
| `FoilPattern` | Only for holographic foil: its rainbow, to tint the metal with | sRGB |

They are all the same size, cut to the card, and line up to the pixel. Every card gets the same files, plain ones too, so a material you make for one card takes the next one's.

- **Normals for**: OpenGL for Blender, Maya and Cinema 4D, DirectX for Unreal and 3ds Max. If raised parts look sunk in, it's the other one.
- **Gloss is in `Roughness` already.** If you use `Clearcoat`, it does the same job a second time, a little shinier. That is harmless, but one is enough.
- **White in `Height`** is as high as the project's **Height** in the [Finish panel](finishes.md#the-projects-foil), 0.3 mm unless you changed it. The window says how much it is. In
  Blender that is **Scale** 0.0003 and **Midlevel** 0 in the Displacement node.

> **In Blender, all at once:** turn on the add-on **Node Wrangler**, select the material's Principled BSDF node, press **Ctrl+Shift+T** and choose the maps of one side, except
> `Height`. The names tell Blender where each belongs, and it connects them.

### Making foil look like foil

Foil shows what is around it. In an empty scene with one lamp it looks grey or black, in Blender as on a real table.

- Give it something to mirror: a studio picture as the world, or two or three large area lights behind the camera.
- Tilt the card. The light runs over the foil as it turns, which makes a short animation worth more than a still.
- **More height reads better from further away.** Real embossing is about 0.3 mm. For a render, try 0.6 in the Finish panel and export again.

**Holographic foil** has no exact match in 3D files, so the object has it as metal with the pattern in its pictures: each grain or shard leans its own way and has its own colour, so
it glitters as the card turns. The colours stay where they are, though. For a rainbow that moves with the light, build it yourself with the mask in `Metallic`.
