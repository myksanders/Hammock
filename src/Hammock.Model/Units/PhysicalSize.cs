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

        /// <summary>2.5 × 3.5 in (63.5 × 88.9 mm): what American card printers call poker size.</summary>
        public static PhysicalSize UsPoker { get; } = new(Length.Inch(2.5m), Length.Inch(3.5m));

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

        /// <summary>59 × 91 mm: "Euro", as in many European board games.</summary>
        public static PhysicalSize Euro { get; } = Mm(59, 91);

        /// <summary>70 × 70 mm: square.</summary>
        public static PhysicalSize Square { get; } = Mm(70, 70);

        /// <summary>51 × 51 mm: mini square.</summary>
        public static PhysicalSize MiniSquare { get; } = Mm(51, 51);

        /// <summary>5 × 7 in (127 × 177.8 mm): jumbo, for display and for cards the whole table reads.</summary>
        public static PhysicalSize Jumbo { get; } = new(Length.Inch(5), Length.Inch(7));

        private static PhysicalSize Mm(long w, long h) => new(Length.From(w, LengthUnit.Millimetre), Length.From(h, LengthUnit.Millimetre));
    }

    /// <summary>Common paper sizes, portrait, for printing sheets of cards.</summary>
    public static class Papers
    {
        /// <summary>210 × 297 mm.</summary>
        public static PhysicalSize A4 { get; } = Mm(210, 297);

        /// <summary>297 × 420 mm.</summary>
        public static PhysicalSize A3 { get; } = Mm(297, 420);

        /// <summary>320 × 450 mm: the sheet many print shops run cards on.</summary>
        public static PhysicalSize Sra3 { get; } = Mm(320, 450);

        /// <summary>8.5 × 11 in.</summary>
        public static PhysicalSize Letter { get; } = In(8.5m, 11);

        /// <summary>8.5 × 14 in.</summary>
        public static PhysicalSize Legal { get; } = In(8.5m, 14);

        /// <summary>11 × 17 in.</summary>
        public static PhysicalSize Tabloid { get; } = In(11, 17);

        /// <summary>12 × 18 in.</summary>
        public static PhysicalSize Arch { get; } = In(12, 18);

        private static PhysicalSize Mm(long w, long h) => new(Length.From(w, LengthUnit.Millimetre), Length.From(h, LengthUnit.Millimetre));

        private static PhysicalSize In(decimal w, decimal h) => new(Length.Inch(w), Length.Inch(h));
    }

    public override string ToString() => $"{Width} × {Height}";
}
