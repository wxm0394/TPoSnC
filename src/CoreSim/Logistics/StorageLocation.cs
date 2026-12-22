namespace SilverCopper.CoreSim.Logistics;

/// <summary>
/// Kind of storage location. Every <see cref="CurrencyLot"/> and <see cref="GoodStack"/>
/// must reside in exactly one location.
/// </summary>
public enum StorageKind
{
    ShipHold,
    Warehouse,
    MarketCounter,
    InTransitHold
}

/// <summary>
/// A storage location (ship hold, warehouse, market counter, or in-transit hold).
/// </summary>
public readonly struct StorageLocation : IEquatable<StorageLocation>
{
    public StorageKind Kind { get; }

    public string Id { get; }

    public StorageLocation(StorageKind kind, string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Storage location ID must not be empty.", nameof(id));
        }

        Kind = kind;
        Id = id;
    }

    public bool Equals(StorageLocation other) => Kind == other.Kind && Id == other.Id;

    public override bool Equals(object? obj) => obj is StorageLocation other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Kind, Id);

    public static bool operator ==(StorageLocation a, StorageLocation b) => a.Equals(b);

    public static bool operator !=(StorageLocation a, StorageLocation b) => !a.Equals(b);

    public override string ToString() => $"{Kind}:{Id}";
}
