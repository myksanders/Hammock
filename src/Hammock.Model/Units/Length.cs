using System.Numerics;

namespace Hammock.Model.Units;

/// <summary>
/// A physical length: card sizes, bleed, margins, stroke widths. Stored as a whole number of EMUs
/// (English Metric Units, as in Office Open XML): 1 mm = 36,000, 1 pt = 12,700, 1 in = 914,400.
/// Millimetres, points, picas and inches all convert to EMUs <em>exactly</em>, so 25.4 mm equals 1 in
/// equals 72 pt, values round-trip without drift, and equality is exact. Resolution is ~0.03 µm.
/// See ADR 0011.
/// </summary>
public readonly record struct Length : IComparable<Length>,
    IAdditionOperators<Length, Length, Length>,
    ISubtractionOperators<Length, Length, Length>,
    IUnaryNegationOperators<Length, Length>,
    IComparisonOperators<Length, Length, bool>
{
    public const long EmuPerMillimetre = 36_000;
    public const long EmuPerCentimetre = 360_000;
    public const long EmuPerPoint = 12_700;
    public const long EmuPerPica = 152_400;
    public const long EmuPerInch = 914_400;

    private Length(long emu) => Emu = emu;

    public static Length Zero { get; }

    /// <summary>The exact stored value. Use the unit properties for anything human-facing.</summary>
    public long Emu { get; }

    public double Millimetres => (double)Emu / EmuPerMillimetre;

    public double Centimetres => (double)Emu / EmuPerCentimetre;

    public double Points => (double)Emu / EmuPerPoint;

    public double Picas => (double)Emu / EmuPerPica;

    public double Inches => (double)Emu / EmuPerInch;

    public static Length FromEmu(long emu) => new(emu);

    /// <summary>A whole number of a unit: always exact.</summary>
    public static Length From(long value, LengthUnit unit) => new(checked(value * EmuPer(unit)));

    /// <summary>
    /// A decimal value in a unit, rounded to the nearest EMU. Exact for any value with up to 3 decimals
    /// in mm, 4 in cm or in, and 2 in pt (a decimal number holds these exactly, unlike a double).
    /// </summary>
    public static Length From(decimal value, LengthUnit unit) => new(decimal.ToInt64(decimal.Round(value * EmuPer(unit), MidpointRounding.ToEven)));

    /// <summary>A value from a calculation (e.g. rendering), rounded to the nearest EMU.</summary>
    public static Length From(double value, LengthUnit unit) => new(RoundToEmu(value * EmuPer(unit)));

    public static Length Millimetre(decimal mm) => From(mm, LengthUnit.Millimetre);

    public static Length Point(decimal pt) => From(pt, LengthUnit.Point);

    public static Length Inch(decimal inches) => From(inches, LengthUnit.Inch);

    /// <summary>This length as a decimal number of <paramref name="unit"/>: exact wherever the unit allows.</summary>
    public decimal In(LengthUnit unit) => (decimal)Emu / EmuPer(unit);

    public static long EmuPer(LengthUnit unit) => unit switch
    {
        LengthUnit.Millimetre => EmuPerMillimetre,
        LengthUnit.Centimetre => EmuPerCentimetre,
        LengthUnit.Inch => EmuPerInch,
        LengthUnit.Point => EmuPerPoint,
        LengthUnit.Pica => EmuPerPica,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
    };

    public static Length operator +(Length left, Length right) => new(checked(left.Emu + right.Emu));

    public static Length operator -(Length left, Length right) => new(checked(left.Emu - right.Emu));

    public static Length operator -(Length value) => new(checked(-value.Emu));

    /// <summary>Scaling rounds to the nearest EMU (≈0.03 µm), far below anything that prints.</summary>
    public static Length operator *(Length length, double factor) => new(RoundToEmu(length.Emu * factor));

    public static Length operator *(double factor, Length length) => length * factor;

    public static Length operator /(Length length, double divisor) => divisor == 0
        ? throw new DivideByZeroException("A length cannot be divided by zero.")
        : new(RoundToEmu(length.Emu / divisor));

    /// <summary>How many times one length fits in another, e.g. cards across a sheet.</summary>
    public static double operator /(Length left, Length right) => right.Emu == 0
        ? throw new DivideByZeroException("Cannot divide by a zero length.")
        : (double)left.Emu / right.Emu;

    public static bool operator <(Length left, Length right) => left.Emu < right.Emu;

    public static bool operator >(Length left, Length right) => left.Emu > right.Emu;

    public static bool operator <=(Length left, Length right) => left.Emu <= right.Emu;

    public static bool operator >=(Length left, Length right) => left.Emu >= right.Emu;

    public static Length Min(Length a, Length b) => a <= b ? a : b;

    public static Length Max(Length a, Length b) => a >= b ? a : b;

    public Length Abs() => Emu < 0 ? -this : this;

    public int CompareTo(Length other) => Emu.CompareTo(other.Emu);

    /// <summary>Invariant, in millimetres, for debugging and logs. UI text goes through <see cref="LengthText"/>.</summary>
    public override string ToString() => LengthText.Format(this, LengthUnit.Millimetre, System.Globalization.CultureInfo.InvariantCulture);

    // Arithmetic stays in whole EMUs. Long.Min/MaxValue bounds are ~2.5e11 km: overflow means a bug.
    private static long RoundToEmu(double emu) => double.IsFinite(emu) && Math.Abs(emu) < long.MaxValue
        ? (long)Math.Round(emu, MidpointRounding.ToEven)
        : throw new ArgumentOutOfRangeException(nameof(emu), emu, "Not a usable length.");
}
