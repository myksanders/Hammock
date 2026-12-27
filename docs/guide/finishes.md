# Finishes: foil, gloss and height

[← Hammock guide](README.md)

> **In a hurry?** Select a layer in the Design tab and press **Foil**, **Gloss** or **Raised** in the **Finish** panel.

A card is more than its colours. Hammock knows three **finishes**, and works them out card by card like everything else:

| Finish | What it is | Print shops call it | 3D programs call it |
|---|---|---|---|
| **Foil** | Metal instead of paper | Foil stamping, or a white underprint on foil stock | Metallic |
| **Gloss** | Clear, shiny varnish | Spot UV | Clear coat, low roughness |
| **Height** | Standing up from the card | Embossing | Bump, displacement, normals |

**White always means more**: more foil, more gloss, higher. You never have to think in underprints.

> **Foil and faux foil are two things.** *Foil* is the real finish. [Faux foil](looks-and-nodes.md#materials) is a ready-made effect that prints a picture of
> foil in ordinary ink. A card can have both.

## Finishing a layer

Select one or more layers. The **Finish** panel, under Fill and outline, has three buttons that work together, so a title can be raised foil:

![A title as raised gold foil on the canvas, and the Finish panel with Foil and Raised turned on](images/finish-panel.png)

- **Foil** makes the layer metal. Its colours are ink over the metal: **white shows bare foil, and a colour tints it**. Black hides it.
- **Gloss** varnishes it.
- **Raised** makes it stand up, rounded off at its edges. A raised layer on another raised layer stands higher.

A finish covers exactly what the layer covers. A layer you can half see through brings half as much foil.

## What covers foil

**A layer above foil covers it**, as a panel of opaque white ink under it would. So text on a foil banner is plain and readable, and you don't have to cut anything
out.

Turn on **Let finishes through** for a layer that is printed straight onto the foil instead. It tints the metal, as on real foil stock.

![One card twice: with layers that cover the foil, and with a banner and a picture that let it through. Beside each, its foil in grey, and the same turned round as a white underprint](images/foil-covering.png)

- Layers with a [blend mode](designing-templates.md#properties) other than Normal always let finishes through.
- Height is never covered. Ink has no thickness, so plain text on a raised panel is raised with it.

## The project's foil

Once something is finished, the panel shows **For the whole project**: every card is made from one sheet of foil and one press.

- **Foil**: silver, gold, holographic, or a colour of your own.
- **Pattern**, for holographic foil: plain, sparkle, rays or cracked ice.
- **Height**: how high something fully raised stands. Real embossing is about 0.3 mm. More shows off better in a render. **Raised** in the panel uses half of
  it, to leave room for one raised layer on another.

## Seeing one finish alone

**View > Finish** changes what the canvas, the gallery and the card window show:

- **All, over the colours**: foil as metal, gloss as a shine, and raised parts lit from the project's light. This is how Hammock starts.
- **Colours only**: the ink, as a printer without foil prints it.
- **Foil alone**, **Gloss alone**, **Height alone**: the finish as a picture in grey, as Photoshop shows a channel. A note beside the project's name says so while it is on.

The shine on the canvas stands still. It is there to show where the foil is, not to judge it by.

## Foil on some cards only

Foil on rare cards only is a [variant rule](card-data-and-rules.md#variant-rules): choose the layer, then **Finish**, then what it should be. **Show only when** works too, for a
layer that is only there to be foil.

> **Foil without changing a colour:** draw a white rectangle over the card, give it the blend mode **Multiply** and turn on **Foil**. White in Multiply can't be
> seen, so all you get is the metal.

## Finishes made of nodes

Three [ready-made effects](looks-and-nodes.md#real-foil-and-height) are the quickest way in: **Foil edge**, **Foil sparkle** and **Raised**. Each has a card in
**Help > Recipe Cards** that shows how it's made.

![The recipe cards of Foil edge, Foil sparkle and Raised: a rose window, a snow globe and a tortoise](images/foil-recipe-cards.png)

The **Look** node at the end of a layer's [look](looks-and-nodes.md) has inputs called **Foil**, **Gloss** and **Height**. Wire any picture into them: a pattern,
a noise, a gradient, scattered stars. White brings all of the finish and black none. What is wired there takes the place of the button in the Finish panel, and the panel says
so.

Nothing wired into **Look** itself means the layer prints no ink and is only a finish.

## Printing cards with finishes

PDFs hold a card's **colours only**, and so do PNG files unless you turn on **Show foil, gloss and height**. A foil card printed at home, or by a shop without a foil plate, shows its ink: white where the foil would be bare. Look at it with
**View > Finish > Colours only** before you print.

## Showing them off

**[View > Card in 3D](cards-in-3d.md)** (Ctrl+3) shows the card you're on as a real one, to turn in the light. It is where holographic foil comes to life: its colours run as the
card moves. You can save a picture or a GIF from it. [Export for 3D](cards-in-3d.md#export-for-3d) writes the card as an object for Blender or another 3D program.
