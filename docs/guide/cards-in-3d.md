# Cards in 3D

[← Hammock guide](README.md)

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

## A 3D object for each card

`Goblin.glb` is the card as an object, ready to render:

- It is at its **real size**, standing upright, with rounded corners and its thickness.
- It has three materials: front, back and edge. Foil is metal, gloss is a clear coat, and raised parts catch the light as real embossing does.
- A `.glb` file opens in Blender (**File > Import > glTF 2.0**), and most other 3D programs and game engines read it too.

> **A card is small.** In a new Blender scene it is a speck beside the cube. Select it and press **.** on the number pad to go to it. If it disappears when you come close,
> lower **Clip Start** in the view's settings, and in the camera's.

## A folder of maps for each card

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

## Making foil look like foil

Foil shows what is around it. In an empty scene with one lamp it looks grey or black, in Blender as on a real table.

- Give it something to mirror: a studio picture as the world, or two or three large area lights behind the camera.
- Tilt the card. The light runs over the foil as it turns, which makes a short animation worth more than a still.
- **More height reads better from further away.** Real embossing is about 0.3 mm. For a render, try 0.6 in the Finish panel and export again.

**Holographic foil** has no exact match in 3D files, so the object has it as metal with the pattern in its pictures: each grain or shard leans its own way and has its own colour, so
it glitters as the card turns. The colours stay where they are, though. For a rainbow that moves with the light, build it yourself with the mask in `Metallic`.
