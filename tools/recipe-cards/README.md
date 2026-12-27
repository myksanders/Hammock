# The recipe cards' tool

Makes [recipe-cards/project](../../recipe-cards), the deck with a card for every ready-made effect
([ADR 0060](../../docs/adr/0060-recipe-cards.md)). Everything on the cards is drawn here in code. The tool isn't shipped; the deck is.

```bash
dotnet run --project tools/recipe-cards -c Release                                # writes the deck
dotnet run --project tools/recipe-cards -c Release -- pictures out 200            # and pictures of it, at 200 pixels an inch
dotnet run --project tools/recipe-cards -c Release -- pictures out 400 faux-foil cloth # only these cards
dotnet run --project tools/recipe-cards -c Release -- pictures out ink            # without foil and height, as it prints at home
dotnet run --project tools/recipe-cards -c Release -- pictures out pdf            # the PDF of the first print setup instead
```

The pictures are a sheet of the fronts, one of the backs, and each card by itself. Look at them: no test can say whether a card is good.

## A card for a new effect
A test fails until every effect in `BuiltInRecipes` has a card.

1. **Draw it** in one of the files in `Cards/`: a method that gives an `Illustration`, its layers and the effects on them. Pick a subject that
   *needs* the effect, not a shape that has it. `Draw.Svg` takes SVG in millimetres, from the card's top left corner; an element's `id` becomes the layer's name.
   Paint past the edge with `Draw.Ground`, and keep text 3 mm inside it.
2. **Add a line** at the end of `Cards/AllCards.cs`: the effect, the drawing, the name's colour, and the nodes to show on the back. A step is
   a node's kind, with `:2` for the second of that kind. The last step is the node that gives the effect's picture, or its height when it leaves the picture as it is (a test checks).
   Show two to four, each one looking different from the one before. `Frame` is the square of the card that the back shows. A step that gives a shape is
   shown filled with the card's `Accent`, and one that gives points with marks of that colour (`Mark` is their size).
   An effect that takes a number from the card (`FromCard`) gets several real cards, one for each of its `Numbers`; they come after the deck.
3. **Run the tool with `pictures`**, look, and commit the deck with the drawing.

The place in the list is the card's identity, and noise starts from it. So new cards go at the end, and the deck's files change only where a card did.

## After changing an effect
Run the tool again: a test compares the deck with what the tool makes. The backs find nodes by their kind and count, so a new node in a recipe can
shift a step to another one. Look at the back again.
