namespace SilverCopper.CoreSim.Intel;

/// <summary>
/// A cache of intelligence about remote port prices. Entries are written only
/// when a ship actually arrives (day-tick step 3). Remote prices are never read
/// live from an order book; the UI reads only this cache.
/// </summary>
public sealed class MarketIntelCache
{
    private readonly Dictionary<(string PortId, string ItemKey), IntelEntry> _entries = new();

    public IReadOnlyDictionary<(string PortId, string ItemKey), IntelEntry> Entries => _entries;

    /// <summary>
    /// Records a delivered intelligence entry. Called only at the arrival step.
    /// </summary>
    public void Deliver(IntelEntry entry)
    {
        _entries[(entry.PortId, entry.ItemKey)] = entry;
    }

    /// <summary>
    /// Gets the cached entry for a remote port/item, or null if none has been
    /// delivered yet. The entry may be stale; it always carries ObservedTick.
    /// </summary>
    public IntelEntry? TryGet(string portId, string itemKey)
    {
        return _entries.TryGetValue((portId, itemKey), out var entry) ? entry : null;
    }

    public bool Contains(string portId, string itemKey) =>
        _entries.ContainsKey((portId, itemKey));
}
