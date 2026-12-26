using System.Collections.Generic;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Intel;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Navigation;

namespace SilverCopper.CoreSim.Agents;

/// <summary>
/// A ship with its own hold storage location, navigation state, and carried
/// intelligence packets. A ship is either in port or sailing a specific edge.
/// </summary>
public sealed class Ship
{
    public long ShipId { get; }

    public string Name { get; }

    public long OwnerHouseId { get; }

    public StorageLocation Hold { get; }

    public string CurrentPortId { get; private set; }

    public MonsoonRoute? CurrentEdge { get; private set; }

    public int DaysAtSea { get; private set; }

    public bool IsSailing => CurrentEdge is not null;

    /// <summary>
    /// Indicates whether the ship attempted to depart but failed because the outbound
    /// monsoon route was closed. When true, the ship pays the higher missed-monsoon berth rate.
    /// </summary>
    public bool HasMissedMonsoon { get; set; }

    /// <summary>
    /// Intelligence packets carried by this ship while at sea. Delivered to the
    /// destination port and owner house on arrival (day-tick step 3).
    /// </summary>
    public List<IntelEntry> CarriedIntel { get; } = new();

    /// <summary>
    /// Maximum number of grid slots in the ship's hold (space constraint).
    /// Each GoodStack occupies 1 slot; CurrencyLot occupies 1 slot.
    /// </summary>
    public int GridSlots { get; }

    /// <summary>
    /// Maximum cargo mass in milligrams (weight constraint).
    /// </summary>
    public long MaxCargoMassMg { get; }

    public Ship(long shipId, string name, long ownerHouseId, StorageLocation hold, string currentPortId, int gridSlots = 20, long maxCargoMassMg = 500000000)
    {
        ShipId = shipId;
        Name = name;
        OwnerHouseId = ownerHouseId;
        Hold = hold;
        CurrentPortId = currentPortId;
        GridSlots = gridSlots;
        MaxCargoMassMg = maxCargoMassMg;
    }

    /// <summary>
    /// Attempts to depart along the given route. Returns false if the route is
    /// not open in the current lunar month (the ship stays in port).
    /// </summary>
    public bool TryDepart(MonsoonRoute route, int currentLunarMonth)
    {
        if (IsSailing)
        {
            throw new InvalidOperationException("Ship is already sailing.");
        }

        if (!route.IsOpenInMonth(currentLunarMonth))
        {
            return false;
        }

        CurrentEdge = route;
        DaysAtSea = 0;
        return true;
    }

    /// <summary>
    /// Advances the ship one day at sea. Returns true when the voyage completes
    /// (the ship arrives at the destination port).
    /// </summary>
    public bool AdvanceAtSea()
    {
        if (CurrentEdge is null)
        {
            throw new InvalidOperationException("Ship is not sailing.");
        }

        DaysAtSea++;
        if (DaysAtSea >= CurrentEdge.TravelDays)
        {
            CurrentPortId = CurrentEdge.To;
            CurrentEdge = null;
            DaysAtSea = 0;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Restores navigation state from a serialized snapshot (used by the
    /// WorldStateSerializer on load). Not for normal gameplay.
    /// </summary>
    public void RestoreNavigation(MonsoonRoute? edge, int daysAtSea)
    {
        CurrentEdge = edge;
        DaysAtSea = daysAtSea;
    }

    public override string ToString() =>
        IsSailing
            ? $"Ship#{ShipId}[{Name}] sailing {CurrentEdge!.From}->{CurrentEdge.To} day {DaysAtSea}/{CurrentEdge.TravelDays}"
            : $"Ship#{ShipId}[{Name}] in port {CurrentPortId}";

    /// <summary>
    /// Gets the current number of occupied grid slots in the ship's hold.
    /// Each CurrencyLot and GoodStack occupies 1 slot.
    /// </summary>
    public int GetOccupiedSlots(StorageRegistry storage)
    {
        int slots = 0;
        slots += storage.GetLotsAt(Hold).Count;
        slots += storage.GetStacksAt(Hold).Count;
        return slots;
    }

    /// <summary>
    /// Gets the current total cargo mass in milligrams in the ship's hold.
    /// </summary>
    public long GetCurrentCargoMassMg(StorageRegistry storage, Dictionary<long, CurrencyLot> lots, Dictionary<long, GoodStack> stacks)
    {
        long totalMass = 0;
        
        foreach (var lotId in storage.GetLotsAt(Hold))
        {
            if (lots.TryGetValue(lotId, out var lot))
            {
                totalMass += lot.Weight.Milligrams;
            }
        }
        
        foreach (var stackId in storage.GetStacksAt(Hold))
        {
            if (stacks.TryGetValue(stackId, out var stack))
            {
                totalMass += stack.Quantity;
            }
        }
        
        return totalMass;
    }

    /// <summary>
    /// Checks if the ship can accept a currency lot (space and weight constraints).
    /// </summary>
    public bool CanAcceptLot(StorageRegistry storage, Dictionary<long, CurrencyLot> lots, Dictionary<long, GoodStack> stacks, CurrencyLot lot)
    {
        int occupiedSlots = GetOccupiedSlots(storage);
        if (occupiedSlots >= GridSlots)
        {
            return false; // No space
        }
        
        long currentMass = GetCurrentCargoMassMg(storage, lots, stacks);
        if (currentMass + lot.Weight.Milligrams > MaxCargoMassMg)
        {
            return false; // Overweight
        }
        
        return true;
    }

    /// <summary>
    /// Checks if the ship can accept a good stack (space and weight constraints).
    /// </summary>
    public bool CanAcceptStack(StorageRegistry storage, Dictionary<long, CurrencyLot> lots, Dictionary<long, GoodStack> stacks, GoodStack stack)
    {
        int occupiedSlots = GetOccupiedSlots(storage);
        if (occupiedSlots >= GridSlots)
        {
            return false; // No space
        }
        
        long currentMass = GetCurrentCargoMassMg(storage, lots, stacks);
        if (currentMass + stack.Quantity > MaxCargoMassMg)
        {
            return false; // Overweight
        }
        
        return true;
    }
}
