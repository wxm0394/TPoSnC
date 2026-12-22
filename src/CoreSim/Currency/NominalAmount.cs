namespace SilverCopper.CoreSim.Currency;

/// <summary>
/// A nominal face value amount tagged with a currency ID.
/// Implicit conversion to <c>float</c>, <c>double</c>, <c>decimal</c>, or <c>int</c> is forbidden.
/// Addition across different currencies is forbidden and throws at runtime.
/// </summary>
public readonly struct NominalAmount : IEquatable<NominalAmount>
{
    public CurrencyId Currency { get; }

    public long Count { get; }

    public NominalAmount(CurrencyId currency, long count)
    {
        if (count < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Nominal count cannot be negative.");
        }

        Currency = currency;
        Count = count;
    }

    /// <summary>
    /// Adds two amounts. Both must share the same currency; otherwise an
    /// <see cref="InvalidOperationException"/> is thrown.
    /// </summary>
    public static NominalAmount operator +(NominalAmount a, NominalAmount b)
    {
        if (a.Currency != b.Currency)
        {
            throw new InvalidOperationException(
                $"Cannot add nominal amounts of different currencies: {a.Currency} and {b.Currency}.");
        }

        return new NominalAmount(a.Currency, a.Count + b.Count);
    }

    public static NominalAmount operator -(NominalAmount a, NominalAmount b)
    {
        if (a.Currency != b.Currency)
        {
            throw new InvalidOperationException(
                $"Cannot subtract nominal amounts of different currencies: {a.Currency} and {b.Currency}.");
        }

        if (a.Count < b.Count)
        {
            throw new InvalidOperationException("Nominal count would become negative.");
        }

        return new NominalAmount(a.Currency, a.Count - b.Count);
    }

    public bool Equals(NominalAmount other) => Currency == other.Currency && Count == other.Count;

    public override bool Equals(object? obj) => obj is NominalAmount other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Currency, Count);

    public static bool operator ==(NominalAmount a, NominalAmount b) => a.Equals(b);

    public static bool operator !=(NominalAmount a, NominalAmount b) => !a.Equals(b);

    public override string ToString() => $"{Count}ￗ{Currency}";
}
