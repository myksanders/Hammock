namespace Hammock.Evaluation.Looks;

/// <summary>The pictures an effect is made from, for whoever keeps or times them one by one.</summary>
public static class EffectTree
{
    /// <summary>The effects <paramref name="effect"/> draws from directly.</summary>
    public static IReadOnlyList<Effect> Inputs(Effect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        return effect switch
        {
            BlurEffect e => [e.Picture],
            OffsetEffect e => [e.Picture],
            AlphaEffect e => [e.Picture],
            FillEffect e => [e.Picture],
            OpacityEffect e => [e.Picture],
            BlendEffect e => [e.Below, e.Above],
            GrowEffect e => [e.Picture],
            DistanceEffect e => [e.Picture],
            InvertEffect e => [e.Picture],
            ThresholdEffect e => [e.Picture],
            LevelsEffect e => [e.Picture],
            CurvesEffect e => [e.Picture],
            HueSaturationEffect e => [e.Picture],
            GradientMapEffect e => [e.Picture],
            MaskEffect e => [e.Picture, e.Mask],
            CompositeEffect e => [e.Picture, e.Other],
            HeightNormalEffect e => [e.Picture],
            LightEffect e => [e.Normals],
            WarpEffect e => [e.Picture, e.By],
            TransformEffect e => [e.Picture],
            StreakBlurEffect e => [e.Picture],
            PatternEffect { Tone: { } tone } => [tone],
            _ => [],
        };
    }

    /// <summary><paramref name="effect"/> and every effect it is made from, each once.</summary>
    public static IReadOnlySet<Effect> All(Effect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        var all = new HashSet<Effect>();
        Add(effect);
        return all;

        void Add(Effect e)
        {
            if (all.Add(e))
            {
                foreach (var input in Inputs(e))
                {
                    Add(input);
                }
            }
        }
    }
}
