namespace Hammock.Model.Units;

/// <summary>A width and height in physical units, such as a card's trim size. Both must be positive.</summary>
public readonly record struct PhysicalSize
{
    public PhysicalSize(Length width, Length height)
    {
        if (width <= Length.Zero || height <= Length.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(width), $"A size must be positive: {width} × {height}.");
        }

        Width = width;
        Height = height;
    }

    public Length Width { get; }

    public Length Height { get; }

    public bool IsPortrait => Height >= Width;

    public PhysicalSize Rotated => new(Height, Width);

    /// <summary>Common card sizes. Games are free to use any other size.</summary>
    public static class Cards
    {
        /// <summary>63 × 88 mm: Magic, Pokémon and most collectible and board games ("poker").</summary>
        public static PhysicalSize Poker { get; } = Mm(63, 88);

        /// <summary>56 × 87 mm: "bridge" size.</summary>
        public static PhysicalSize Bridge { get; } = Mm(56, 87);

        /// <summary>59 × 86 mm: Yu-Gi-Oh! and Japanese standard.</summary>
        public static PhysicalSize Japanese { get; } = Mm(59, 86);

        /// <summary>70 × 120 mm: tarot.</summary>
        public static PhysicalSize Tarot { get; } = Mm(70, 120);

        /// <summary>41 × 63 mm: mini American.</summary>
        public static PhysicalSize MiniAmerican { get; } = Mm(41, 63);

        /// <summary>44 × 68 mm: mini European.</summary>
        public static PhysicalSize MiniEuropean { get; } = Mm(44, 68);

        private static PhysicalSize Mm(long w, long h) => new(Length.From(w, LengthUnit.Millimetre), Length.From(h, LengthUnit.Millimetre));
    }

    public override string ToString() => $"{Width} × {Height}";
}
