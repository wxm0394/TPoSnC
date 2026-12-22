using SilverCopper.CoreSim.Intel;

namespace SilverCopper.CoreSim.Snapshots;

/// <summary>
/// A read-only snapshot of what a trading house is permitted to see, clipped by
/// information-fog permissions. Local port prices are live; remote port prices
/// come only from the house's MarketIntelCache.
/// </summary>
public sealed class HouseSnapshot
{
    public long HouseId { get; }

    public string CurrentPortId { get; }

    /// <summary>Live local prices for the port the agent is currently at.</summary>
    public IReadOnlyDictionary<string, long> LocalPrices { get; }

    /// <summary>Remote prices, only from delivered intelligence.</summary>
    public IReadOnlyDictionary<(string PortId, string ItemKey), IntelEntry> RemoteIntel { get; }

    public HouseSnapshot(
        long houseId,
        string currentPortId,
        IReadOnlyDictionary<string, long> localPrices,
        IReadOnlyDictionary<(string PortId, string ItemKey), IntelEntry> remoteIntel)
    {
        HouseId = houseId;
        CurrentPortId = currentPortId;
        LocalPrices = localPrices;
        RemoteIntel = remoteIntel;
    }
}
