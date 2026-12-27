using Hammock.Rendering.Space;

namespace Hammock.App.Drawing;

/// <summary>A movement of the card that ends as it began (ADR 0064), so that it can be shown again and again without a seam.</summary>
/// <param name="AllRound">Whether the card turns all the way round, or sways about the way it is held.</param>
/// <param name="Seconds">How long once round takes.</param>
internal sealed record CardLoop(bool AllRound, double Seconds)
{
    // How much the card lingers when it faces you and hurries when only its edge shows.
    private const double Linger = 0.2;
    private const double SwayTurn = 0.4;
    private const double SwayTip = 0.17;

    /// <summary>How a card <paramref name="held"/> so is <paramref name="part"/> of the way through; whole numbers are the start again.</summary>
    public CardPose At(CardPose held, double part)
    {
        var round = 2 * Math.PI * (part - Math.Floor(part));
        if (AllRound)
        {
            // From the side that shows, straight on.
            return new CardPose((Math.Round(held.Turn / Math.PI) * Math.PI) + round - (Linger * Math.Sin(2 * round)), held.Tip);
        }

        // Round a small ring rather than there and back, so the light on the foil never stops moving.
        return new CardPose(held.Turn + (SwayTurn * Math.Sin(round)), Math.Clamp(held.Tip + (SwayTip * Math.Cos(round)), -CardMotion.MostTip, CardMotion.MostTip));
    }
}
