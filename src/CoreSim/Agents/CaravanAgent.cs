using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Intel;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Navigation;

namespace SilverCopper.CoreSim.Agents;

/// <summary>
/// An NPC caravan agent that travels between ports on a fixed schedule.
/// Caravans carry goods and currency, and deliver market intel when they arrive.
/// Unlike player ships, caravans are autonomous and do not require commands.
/// </summary>
public sealed class CaravanAgent
{
    public long CaravanId { get; }

    public string Name { get; }

    public long OwnerHouseId { get; } // 0 = NPC-owned (no player house)

    public StorageLocation Hold { get; }

    public string CurrentPortId { get; private set; }

    public MonsoonRoute? CurrentEdge { get; private set; }

    public int DaysAtSea { get; private set; }

    public bool IsSailing => CurrentEdge is not null;

    /// <summary>
    /// Intel entries carried by this caravan. Delivered on arrival.
    /// </summary>
    public List<IntelEntry> CarriedIntel { get; } = new();

    public CaravanAgent(
        long caravanId,
        string name,
        StorageLocation hold,
        string currentPortId)
    {
        CaravanId = caravanId;
        Name = name;
        Hold = hold;
        CurrentPortId = currentPortId;
        OwnerHouseId = 0; // NPC-owned
    }

    /// <summary>
    /// Attempts to depart on the given route. Returns true if departure succeeds.
    /// </summary>
    public bool TryDepart(MonsoonRoute route, int currentLunarMonth)
    {
        if (IsSailing)
        {
            return false; // Already at sea
        }

        if (!route.IsOpenInMonth(currentLunarMonth))
        {
            return false; // Route not open this month
        }

        CurrentEdge = route;
        DaysAtSea = 0;
        return true;
    }

    /// <summary>
    /// Advances the caravan one day at sea. Returns true if the caravan arrives.
    /// </summary>
    public bool AdvanceAtSea()
    {
        if (!IsSailing || CurrentEdge is null)
        {
            return false;
        }

        DaysAtSea++;
        if (DaysAtSea >= CurrentEdge.TravelDays)
        {
            // Arrive at destination
            CurrentPortId = CurrentEdge.To;
            CurrentEdge = null;
            DaysAtSea = 0;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Restores navigation state after deserialization.
    /// </summary>
    public void RestoreNavigation(MonsoonRoute? edge, int daysAtSea)
    {
        CurrentEdge = edge;
        DaysAtSea = daysAtSea;
    }

    public override string ToString() =>
        $"Caravan#{CaravanId}[{Name}] at {CurrentPortId}, sailing={IsSailing}";
}
