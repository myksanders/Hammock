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
            ShapeFillEffect e => [.. Steering(e.Shape)],
            FillCopiesEffect e => [.. Steering(e.Shape), .. Steering(e.Points)],
            PictureCopiesEffect e => [e.Picture, .. Steering(e.Points)],
            _ => [],
        };
    }

    // The pictures that say how large, how turned or where some points are, wherever in a shape they are.
    private static IEnumerable<Effect> Steering(LookShape shape) => shape switch
    {
        OffsetShape s => Steering(s.Shape),
        RoundShape s => Steering(s.Shape),
        OutlineShape s => Steering(s.Shape),
        CombineShape s => [.. Steering(s.First), .. Steering(s.Second)],
        CopiesShape s => [.. Steering(s.Shape), .. Steering(s.Points)],
        TransformShape s => Steering(s.Shape),
        RoughShape s => Steering(s.Shape),
        DashShape s => Steering(s.Shape),
        _ => [],
    };

    private static IEnumerable<Effect> Steering(LookPoints points) => points switch
    {
        EdgePoints p => Steering(p.Shape),
        ScatterPoints p => Steering(p.Shape),
        VariedPoints { By: { } by } p => [.. Steering(p.Points), by],
        VariedPoints p => Steering(p.Points),
        _ => [],
    };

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
