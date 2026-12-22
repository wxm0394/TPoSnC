namespace SilverCopper.CoreSim.Currency;

/// <summary>
/// Identifier for a currency type (e.g. <c>qing_wenyin</c>, <c>kan_ei_tsuho</c>).
/// </summary>
public readonly struct CurrencyId : IEquatable<CurrencyId>
{
    public string Value { get; }

    public CurrencyId(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Currency ID must not be empty.", nameof(value));
        }

        Value = value;
    }

    public static implicit operator string(CurrencyId id) => id.Value;

    public bool Equals(CurrencyId other) => Value == other.Value;

    public override bool Equals(object? obj) => obj is CurrencyId other && Equals(other);

    public override int GetHashCode() => Value.GetHashCode();

    public static bool operator ==(CurrencyId a, CurrencyId b) => a.Value == b.Value;

    public static bool operator !=(CurrencyId a, CurrencyId b) => a.Value != b.Value;

    public override string ToString() => Value;
}
