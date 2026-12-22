using SilverCopper.CoreSim.Logistics;

namespace SilverCopper.CoreSim.Agents;

/// <summary>
/// A trading house (商馆). It owns warehouses and ships. Its wealth is a query
/// over its storage locations, never a stored spendable balance.
/// </summary>
public sealed class TradingHouse
{
    public long HouseId { get; }

    public string Name { get; }

    public StorageLocation HomeWarehouse { get; }

    public TradingHouse(long houseId, string name, StorageLocation homeWarehouse)
    {
        HouseId = houseId;
        Name = name;
        HomeWarehouse = homeWarehouse;
    }

    public override string ToString() => $"House#{HouseId}[{Name}]";
}
