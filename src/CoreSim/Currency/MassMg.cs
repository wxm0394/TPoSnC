namespace SilverCopper.CoreSim.Currency;

/// <summary>
/// Economic mass in milligrams. The single atomic unit of economic mass.
/// Underlying type is <c>long</c>. No parallel float/double mass scale is allowed.
/// </summary>
public readonly struct MassMg : IEquatable<MassMg>, IComparable<MassMg>
{
    public long Milligrams { get; }

    public MassMg(long milligrams)
    {
        if (milligrams < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(milligrams), "Mass cannot be negative.");
        }

        Milligrams = milligrams;
    }

    public static explicit operator long(MassMg m) => m.Milligrams;

    public static MassMg operator +(MassMg a, MassMg b) => new(a.Milligrams + b.Milligrams);

    public static MassMg operator -(MassMg a, MassMg b) => new(a.Milligrams - b.Milligrams);

    public static MassMg operator *(MassMg a, long factor) => new(a.Milligrams * factor);

    public static MassMg operator /(MassMg a, long divisor)
    {
        if (divisor == 0)
        {
            throw new DivideByZeroException("Cannot divide mass by zero.");
        }

        return new MassMg(a.Milligrams / divisor);
    }

    public bool Equals(MassMg other) => Milligrams == other.Milligrams;

    public override bool Equals(object? obj) => obj is MassMg other && Equals(other);

    public override int GetHashCode() => Milligrams.GetHashCode();

    public int CompareTo(MassMg other) => Milligrams.CompareTo(other.Milligrams);

    public static bool operator ==(MassMg a, MassMg b) => a.Milligrams == b.Milligrams;

    public static bool operator !=(MassMg a, MassMg b) => a.Milligrams != b.Milligrams;

    public static bool operator <(MassMg a, MassMg b) => a.Milligrams < b.Milligrams;

    public static bool operator >(MassMg a, MassMg b) => a.Milligrams > b.Milligrams;

    public override string ToString() => $"{Milligrams}mg";
}
