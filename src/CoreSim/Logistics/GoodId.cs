namespace SilverCopper.CoreSim.Logistics;

/// <summary>
/// Identifier for a physical good (e.g. <c>raw_silk</c>, <c>copper_ingot</c>, <c>rice</c>).
/// </summary>
public readonly struct GoodId : IEquatable<GoodId>
{
    public string Value { get; }

    public GoodId(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Good ID must not be empty.", nameof(value));
        }

        Value = value;
    }

    public static implicit operator string(GoodId id) => id.Value;

    public bool Equals(GoodId other) => Value == other.Value;

    public override bool Equals(object? obj) => obj is GoodId other && Equals(other);

    public override int GetHashCode() => Value.GetHashCode();

    public static bool operator ==(GoodId a, GoodId b) => a.Value == b.Value;

    public static bool operator !=(GoodId a, GoodId b) => a.Value != b.Value;

    public override string ToString() => Value;
}
