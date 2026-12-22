namespace SilverCopper.CoreSim.Currency;

/// <summary>
/// Purity in basis points (万分比整数), closed interval <c>0..10000</c>.
/// <c>9350</c> means 九成三五. No float/double storage is allowed.
/// </summary>
public readonly struct PurityBps : IEquatable<PurityBps>, IComparable<PurityBps>
{
    public const int MinBps = 0;
    public const int MaxBps = 10000;

    public int Bps { get; }

    public PurityBps(int bps)
    {
        if (bps < MinBps || bps > MaxBps)
        {
            throw new ArgumentOutOfRangeException(nameof(bps), $"Purity must be in [{MinBps}, {MaxBps}], got {bps}.");
        }

        Bps = bps;
    }

    public static explicit operator int(PurityBps p) => p.Bps;

    public bool Equals(PurityBps other) => Bps == other.Bps;

    public override bool Equals(object? obj) => obj is PurityBps other && Equals(other);

    public override int GetHashCode() => Bps.GetHashCode();

    public int CompareTo(PurityBps other) => Bps.CompareTo(other.Bps);

    public static bool operator ==(PurityBps a, PurityBps b) => a.Bps == b.Bps;

    public static bool operator !=(PurityBps a, PurityBps b) => a.Bps != b.Bps;

    public static bool operator <(PurityBps a, PurityBps b) => a.Bps < b.Bps;

    public static bool operator >(PurityBps a, PurityBps b) => a.Bps > b.Bps;

    public override string ToString() => $"{Bps}bps";
}
