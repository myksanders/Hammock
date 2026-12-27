# A card in 3D, by one shader

The first test for [the finishes plan](../../docs/plans/finishes.md): `card.sksl` draws a tilted card with silver or holographic foil, gloss,
relief, rounded corners and a shadow from the three pictures in `maps/`. It is rough: the back, the card's thickness and a movable light are missing.

Run in SkiaSharp 3.119.4 on a processor alone, a picture of 800 × 800 took 1.3 s. Speed on a graphics card hasn't been measured.
The maps were drawn in code for this test.
