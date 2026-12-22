using SilverCopper.CoreSim.Intel;

namespace SilverCopper.CoreSim.Snapshots;

/// <summary>
/// Builds permission-clipped read-only snapshots for a trading house.
/// The house reads live prices only for the port it is currently at; all other
/// ports are read only through its MarketIntelCache.
/// </summary>
public static class SnapshotFactory
{
    public static HouseSnapshot Capture(
        long houseId,
        string currentPortId,
        IReadOnlyDictionary<string, long> localPrices,
        MarketIntelCache intelCache)
    {
        return new HouseSnapshot(houseId, currentPortId, localPrices, intelCache.Entries);
    }
}
