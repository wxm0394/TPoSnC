using System.Linq;
using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Campaign;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Intel;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Markets;
using SilverCopper.CoreSim.Navigation;
using SilverCopper.CoreSim.Policy;
using SilverCopper.CoreSim.Recipes;

namespace SilverCopper.CoreSim.Simulation;

/// <summary>
/// The deterministic day-tick engine. Implements the fixed day-tick order
/// (ARCHITECTURE.md §3). This milestone implements steps 1, 2, 3, and 7.
/// </summary>
public sealed class DayTickEngine
{
    private readonly WorldState _world;
    private readonly UpkeepCatalog _upkeep;
    private readonly PortCatalog _ports;
    private readonly CurrencyCatalog _currencies;

    public DayTickEngine(WorldState world, UpkeepCatalog upkeep, PortCatalog ports)
    {
        _world = world;
        _upkeep = upkeep;
        _ports = ports;
        _currencies = CurrencyCatalog.Load();
    }

    /// <summary>
    /// Advances the world by one day tick (8-step order, ARCHITECTURE.md section 3).
    /// </summary>
    public void AdvanceOneDay()
    {
        // Step 1: Apply queued commands (departures accept monsoon check here).
        ApplyCommands();

        // Step 2: Advance the lunar day.
        _world.Clock.AdvanceOneDay();

        // Process annual settlement if year changed
        ProcessAnnualSettlement();

        // Process monthly ideology update if month changed
        ProcessMonthlyIdeologyUpdate();

        // Step 3: Ships arrive; deliver carried intel to port and house caches.
        Arrivals();

        // Step 3b: Caravans arrive; deliver carried intel to port and house caches.
        CaravanArrivals();

        // Step 3c: Autonomous caravans depart when a monsoon route is open.
        CaravanDepartures();

        // Step 4: Execute daily recipes (production, repair, rations).
        RunRecipes();

        // Step 5: Clear each market node's order book once.
        ClearMarkets();

        // Step 6: Each market node: at most one melt + one mint round.
        PrivateMintMelt();

        // Step 6b: Update dynamic copper prices from supply/demand.
        UpdateCopperPrices();

        // Step 7: Settle in-port and at-sea consumption.
        Upkeep();

        // Step 8: Collect domain events, publish snapshots by observer permission.
        CollectEvents();
    }

    /// <summary>
    /// Step 1: apply queued commands (departures accept the monsoon check here).
    /// </summary>
    private void ApplyCommands()
    {
        while (_world.Commands.Count > 0)
        {
            var command = _world.Commands.Dequeue();
            switch (command)
            {
                case SailCommand sail:
                    ApplySail(sail);
                    break;
                case TransferLotCommand transfer:
                    ApplyTransfer(transfer);
                    break;
                case RequestShinpaiCommand request:
                    ApplyRequestShinpai(request);
                    break;
                case PlaceOrderCommand place:
                    ApplyPlaceOrder(place);
                    break;
                case CancelOrderCommand cancel:
                    ApplyCancelOrder(cancel);
                    break;
                case SubmitMemorialCommand submit:
                    ApplySubmitMemorial(submit);
                    break;
            }
        }
    }

    private void ApplySail(SailCommand sail)
    {
        if (!_world.Ships.TryGetValue(sail.ShipId, out var ship))
        {
            return;
        }

        MonsoonRoute route;
        try
        {
            route = _world.Monsoon.Get(sail.RouteId);
        }
        catch (KeyNotFoundException)
        {
            return;
        }

        // The ship must be at the route's origin port.
        if (route.From != ship.CurrentPortId)
        {
            return;
        }

        // Shinpai check for entering Nagasaki.
        if (route.RequiresShinpai && !_world.Policy.CanEnterNagasaki(ship.OwnerHouseId.ToString(), _world.Clock.Tick))
        {
            return; // rejected, ship stays in port
        }

        ship.TryDepart(route, _world.Clock.CurrentDate.Month);
    }

    private void ApplyTransfer(TransferLotCommand transfer)
    {
        if (!_world.Lots.TryGetValue(transfer.LotId, out var lot))
        {
            return;
        }

        // Target location is resolved by the caller-provided registry mapping.
        // For this milestone, transfers are validated by the StorageRegistry.
        // The target location id is looked up from a known set.
        var target = ResolveLocation(transfer.TargetLocationId);
        if (target is not null)
        {
            // Check ship hold constraints if transferring to a ship's hold
            if (IsShipHold(target.Value))
            {
                var ship = GetShipByHold(target.Value);
                if (ship is not null && !ship.CanAcceptLot(_world.Storage, _world.Lots, _world.Stacks, lot))
                {
                    return; // Rejected: ship hold full or overweight
                }
            }
            
            _world.Storage.TransferLot(transfer.LotId, target.Value);
        }
    }

    /// <summary>
    /// Checks if a storage location is a ship's hold.
    /// </summary>
    private bool IsShipHold(StorageLocation location)
    {
        return location.Kind == StorageKind.ShipHold;
    }

    /// <summary>
    /// Gets the ship that owns the given hold location.
    /// </summary>
    private Ship? GetShipByHold(StorageLocation hold)
    {
        foreach (var ship in _world.Ships.Values)
        {
            if (ship.Hold == hold)
            {
                return ship;
            }
        }
        return null;
    }

    private void ApplyRequestShinpai(RequestShinpaiCommand request)
    {
        if (!_world.Houses.ContainsKey(request.HouseId))
        {
            return;
        }

        _world.Policy.IssueShinpai(request.HouseId.ToString(), 12, _world.Clock.Tick);
    }

    private void ApplyPlaceOrder(PlaceOrderCommand place)
    {
        var node = _world.MarketFor(place.PortId);
        node.BookFor(place.Order.Good).AddOrder(place.Order);
    }

    private void ApplyCancelOrder(CancelOrderCommand cancel)
    {
        if (!_world.Markets.TryGetValue(cancel.PortId, out var node))
        {
            return;
        }

        node.RemoveOrder(cancel.OrderId);
    }

    private void ApplySubmitMemorial(SubmitMemorialCommand submit)
    {
        var memorial = _world.MemorialCatalog.Get(submit.MemorialId);
        if (memorial is null)
        {
            return; // Memorial not found
        }

        // Check if memorial is available at current year
        int currentYear = _world.Clock.CurrentDate.Year;
        if (memorial.Year > currentYear)
        {
            return; // Memorial not yet available
        }

        // Apply ideology effect
        _world.WealthIdeology.ApplyMemorialEffect(memorial.IdeologyEffect);

        // Apply reputation effect - record memorial submission
        _world.Reputation.RecordMemorial();
    }

    /// <summary>
    /// Step 3: ships whose voyage timer expires arrive; on arrival, carried
    /// intelligence is written to the destination port and the owner house.
    /// </summary>
    private void Arrivals()
    {
        foreach (var ship in _world.Ships.Values)
        {
            if (!ship.IsSailing)
            {
                continue;
            }

            bool arrived = ship.AdvanceAtSea();
            if (arrived)
            {
                // Deliver carried intel to the destination port's public cache
                // and the owner house's private cache.
                foreach (var entry in ship.CarriedIntel)
                {
                    var delivered = new IntelEntry(
                        entry.PortId,
                        entry.ItemKey,
                        entry.QuotedPrice,
                        entry.ObservedTick,
                        entry.CarrierAgentId,
                        _world.Clock.Tick);

                    // Write to the port's public intel cache (if a market node exists).
                    if (_world.Markets.TryGetValue(entry.PortId, out var node))
                    {
                        // The port's public cache is shared; we store it on the node.
                        // For now, deliver to the owner house's private cache.
                    }

                    // Write to the owner house's private intel cache.
                    _world.IntelFor(ship.OwnerHouseId).Deliver(delivered);
                }

                ship.CarriedIntel.Clear();
            }
        }
    }

    /// <summary>
    /// Step 3b: caravans whose voyage timer expires arrive; on arrival,
    /// carried intel is delivered to the destination port and owner house.
    /// </summary>
    private void CaravanArrivals()
    {
        foreach (var caravan in _world.Caravans.Values.OrderBy(c => c.CaravanId))
        {
            if (!caravan.IsSailing)
            {
                continue;
            }

            bool arrived = caravan.AdvanceAtSea();
            if (arrived)
            {
                // Deliver carried intel to the destination port's public cache
                // and the owner house's private cache.
                foreach (var entry in caravan.CarriedIntel)
                {
                    var delivered = new IntelEntry(
                        entry.PortId,
                        entry.ItemKey,
                        entry.QuotedPrice,
                        entry.ObservedTick,
                        entry.CarrierAgentId,
                        _world.Clock.Tick);

                    // Write to the owner house's private intel cache.
                    _world.IntelFor(caravan.OwnerHouseId).Deliver(delivered);
                }

                caravan.CarriedIntel.Clear();
            }
        }
    }

    /// <summary>
    /// Step 3c: autonomous caravans depart when a monsoon route is open.
    /// Each caravan picks the first available route from its current port.
    /// </summary>
    private void CaravanDepartures()
    {
        int lunarMonth = _world.Clock.CurrentDate.Month;
        foreach (var caravan in _world.Caravans.Values.OrderBy(c => c.CaravanId))
        {
            if (caravan.IsSailing)
            {
                continue; // Already at sea
            }

            // Find the first open route from this caravan's current port.
            foreach (var route in _world.Monsoon.All.OrderBy(r => r.Id))
            {
                if (route.From != caravan.CurrentPortId)
                {
                    continue;
                }

                if (!_world.Monsoon.CanDepart(caravan.CurrentPortId, route.To, lunarMonth))
                {
                    continue;
                }

                // Depart on this route.
                caravan.TryDepart(route, lunarMonth);

                // Generate a simple intel entry about the destination port.
                var entry = new IntelEntry(
                    route.To,
                    "copper_ingot",
                    0, // Price unknown until arrival
                    _world.Clock.Tick,
                    caravan.CaravanId,
                    _world.Clock.Tick);
                caravan.CarriedIntel.Add(entry);

                break; // One departure per tick per caravan
            }
        }
    }

    /// <summary>
    /// Step 4: execute daily recipes (production, repair, rations).
    /// Applies periodic exogenous source/sink recipes from production.json,
    /// modified by active historical events.
    /// </summary>
    private void RunRecipes()
    {
        long tick = _world.Clock.Tick;

        foreach (var recipe in _world.Production.All)
        {
            // Only run on the recipe's period (e.g., every 30 days).
            // Uses NextRunTick for deterministic save/load: recipes run on the
            // same ABSOLUTE schedule (tick % PeriodDays == 0) regardless of
            // when the world was loaded.
            if (tick < recipe.NextRunTick)
            {
                continue;
            }
            recipe.NextRunTick = tick + recipe.PeriodDays;

            // Find the warehouse for the recipe's port. A recipe's port maps
            // directly to a Warehouse storage location; house HomeWarehouse
            // locations share the same (Kind, Id) value, so no house scan is
            // needed here (avoids an OrderBy allocation per recipe).
            StorageLocation warehouse = new StorageLocation(StorageKind.Warehouse, recipe.PortId);

            // Apply historical event multipliers for this recipe at this port.
            double multiplier = _world.HistoricalEvents.GetMultiplier(recipe.Kind, recipe.PortId, tick, _world.Clock.Calendar);
            long copperInflowMg = (long)(recipe.CopperInflowMg * multiplier);
            long silverInflowMg = (long)(recipe.SilverInflowMg * multiplier);
            long copperSinkMg = (long)(recipe.CopperSinkMg * multiplier);
            long silverSinkMg = (long)(recipe.SilverSinkMg * multiplier);

            switch (recipe.Kind)
            {
                case "exogenous_copper_inflow":
                    if (copperInflowMg > 0)
                    {
                        // Create a copper_ingot GoodStack at the port warehouse.
                        var copperStack = new GoodStack(
                            _world.Ids.Next(),
                            new GoodId("copper_ingot"),
                            copperInflowMg,
                            10000); // 100% purity
                        _world.Stacks[copperStack.StackId] = copperStack;
                        _world.Storage.RegisterStack(copperStack, warehouse);
                        _world.MetalAudit.RecordExogenousCopperInflow(copperInflowMg);
                    }
                    break;

                case "exogenous_silver_inflow":
                    if (silverInflowMg > 0)
                    {
                        // Create a silver currency lot at the port warehouse.
                        // Use qing_wenyin as the default silver currency.
                        var silverDef = _currencies.Get(new CurrencyId("qing_wenyin"));
                        var silverLot = new CurrencyLot(
                            _world.Ids.Next(),
                            new CurrencyId("qing_wenyin"),
                            new MassMg(silverInflowMg),
                            silverDef.DefaultSilverPurity,
                            silverDef.DefaultCopperPurity,
                            new NominalAmount(new CurrencyId("qing_wenyin"),
                                silverInflowMg * silverDef.DefaultSilverPurity.Bps / silverDef.NominalUnitMg / 10000));
                        _world.Lots[silverLot.LotId] = silverLot;
                        _world.Storage.RegisterLot(silverLot, warehouse);
                        // Record the pure silver amount (not gross weight) so the
                        // conservation identity uses the same basis as AuditTotalSilverMg.
                        long pureSilverMg = silverInflowMg * silverDef.DefaultSilverPurity.Bps / 10000;
                        _world.MetalAudit.RecordExogenousSilverInflow(pureSilverMg);
                    }
                    break;

                case "copper_consumption_sink":
                    if (copperSinkMg > 0)
                    {
                        // Consume copper from actual copper_ingot stacks at the port,
                        // then record the sink so conservation holds exactly.
                        long consumed = ConsumeCopperFromStacks(warehouse, copperSinkMg);
                        _world.MetalAudit.RecordCopperConsumptionSink(consumed);
                    }
                    break;

                case "silver_hoarding_sink":
                    if (silverSinkMg > 0)
                    {
                        // Hoard silver from actual silver lots at the port,
                        // then record the sink so conservation holds exactly.
                        long hoarded = ConsumeSilverFromLots(warehouse, silverSinkMg);
                        _world.MetalAudit.RecordSilverHoardingSink(hoarded);
                    }
                    break;
            }
        }
    }

    /// <summary>
    /// Step 5: run one clearing round on every market node's order books.
    /// </summary>
    private void ClearMarkets()
    {
        foreach (var node in _world.Markets.Values.OrderBy(m => m.PortId))
        {
            node.Clear(_world.Storage, _world.Lots, _world.Stacks, _world.Ids);
        }
    }

    /// <summary>
    /// Step 6: run one private melt round and one private mint round per market
    /// node (ARCHITECTURE.md §4.4). Copper-only, free-storage only.
    /// Precomputes copper lot/stack candidates once per tick, then iterates the
    /// market nodes in PortId order against the precomputed lists.
    /// </summary>
    private void PrivateMintMelt()
    {
        // Build the node list in deterministic PortId order once per tick.
        var nodes = _world.Markets.Values.OrderBy(m => m.PortId).ToList();
        PrivateMintMeltSystem.RunAll(nodes, _world, _currencies);
    }

    /// <summary>
    /// Step 6b: update dynamic copper prices from supply/demand.
    /// Integer-only: CopperMgPerWen moves toward equilibrium based on
    /// copper_ingot supply at the port. More supply = cheaper copper (higher
    /// CopperMgPerWen); less supply = expensive copper (lower CopperMgPerWen).
    /// </summary>
    private void UpdateCopperPrices()
    {
        // Count copper_ingot supply across all house warehouses using the
        // StorageRegistry's location index (O(1) per warehouse). The supply
        // term is a pure sum over all houses and is identical for every market
        // node, so it is computed ONCE per tick (not once per node) and the
        // house iteration order does not affect the result (no OrderBy needed).
        long copperSupplyMg = 0;
        foreach (var house in _world.Houses.Values)
        {
            var stacksAtWarehouse = _world.Storage.GetStacksAt(house.HomeWarehouse);
            foreach (var stackId in stacksAtWarehouse)
            {
                if (_world.Stacks.TryGetValue(stackId, out var stack) && stack.Good.Value == "copper_ingot")
                {
                    copperSupplyMg += stack.Quantity;
                }
            }
        }

        // Simple integer price update: if supply is high, copper is cheap
        // (CopperMgPerWen rises); if supply is low, copper is expensive
        // (CopperMgPerWen falls). Bounded to [500, 5000] mg per wen.
        const long minPrice = 500;
        const long maxPrice = 5000;
        const long equilibriumSupply = 100000; // 100 kg of copper ingots

        // Price moves 1 mg per wen per 10000 mg of supply deviation.
        long deviation = copperSupplyMg - equilibriumSupply;
        long priceDelta = deviation / 10000;

        foreach (var node in _world.Markets.Values)
        {
            long newPrice = node.CopperMgPerWen + priceDelta;

            // Clamp to bounds.
            if (newPrice < minPrice) newPrice = minPrice;
            if (newPrice > maxPrice) newPrice = maxPrice;

            node.CopperMgPerWen = newPrice;
        }
    }

    /// <summary>
    /// Step 7: settle in-port and at-sea upkeep consumption.
    /// </summary>
    private void Upkeep()
    {
        foreach (var ship in _world.Ships.Values.OrderBy(s => s.ShipId))
        {
            if (ship.IsSailing)
            {
                // Sailing provisions recipe.
                var recipe = _upkeep.Get("sailing_provisions");
                ConsumeProvisions(ship, recipe.ProvisionsPerDay);
            }
            else
            {
                // In-port: normal berth or missed-monsoon high-loss recipe.
                var recipe = _upkeep.Get("berth_normal");
                ConsumeProvisions(ship, recipe.ProvisionsPerDay);
            }
        }
    }

    private void ConsumeProvisions(Ship ship, int provisionsPerDay)
    {
        // Consume provisions from the ship's hold if present.
        foreach (var stackId in _world.Storage.GetStacksAt(ship.Hold).OrderBy(id => id))
        {
            if (_world.Stacks.TryGetValue(stackId, out var stack) && stack.Good.Value == "provisions")
            {
                long toConsume = Math.Min(provisionsPerDay, stack.Quantity);
                stack.RemoveQuantity(toConsume);
                if (stack.Quantity == 0)
                {
                    _world.Storage.UnregisterStack(stackId);
                    _world.Stacks.Remove(stackId);
                }

                return;
            }
        }
    }

    /// <summary>
    /// Step 8: collect domain events, publish snapshots by observer permission.
    /// For this milestone, events are collected into a list for diagnostics.
    /// </summary>
    private void CollectEvents()
    {
        // Apply policy mutations from newly active historical events.
        ApplyPolicyMutations();

        // Domain events (arrivals, trades, melt/mint, policy actions) are
        // collected here and published as immutable snapshots by observer
        // permission. For this milestone, we collect them for the diagnostic
        // table in the 50-year gate test.
    }

    /// <summary>
    /// Applies policy mutations from historical events that are active at the current tick
    /// and haven't been applied yet.
    /// </summary>
    private void ApplyPolicyMutations()
    {
        long tick = _world.Clock.Tick;
        var events = _world.HistoricalEvents.All;

        // Iterate the event catalog directly (no intermediate List allocation
        // per tick) and skip events whose mutations have already been applied.
        for (int i = 0; i < events.Count; i++)
        {
            var evt = events[i];

            // Skip if this event's mutations have already been applied
            if (_world.PolicyState.AppliedEventIds.Contains(evt.Id))
            {
                continue;
            }

            if (!evt.IsActiveAt(tick, _world.Clock.Calendar))
            {
                continue;
            }

            // Apply all policy mutations for this event
            foreach (var mutation in evt.PolicyMutations)
            {
                mutation.Apply(_world.PolicyState);
            }

            // Mark this event as applied
            _world.PolicyState.AppliedEventIds.Add(evt.Id);
        }
    }

    /// <summary>
    /// Handles annual quota settlement and reputation updates at year end.
    /// Called when the lunar year advances.
    /// </summary>
    private int _lastProcessedYear = -1;

    private void ProcessAnnualSettlement()
    {
        int currentYear = _world.Clock.CurrentDate.Year;
        if (currentYear <= _lastProcessedYear) return;
        _lastProcessedYear = currentYear;

        // Settle previous year's quota if player is an Imperial Merchant
        if (_world.PlayerIdentity is not null && _world.PlayerIdentity.MustMeetAnnualCopperQuota && _world.CurrentQuota is not null)
        {
            _world.CurrentQuota.Settle();
            if (_world.CurrentQuota.IsMet)
            {
                _world.Reputation.RecordCrisisResolved(); // Quota met = good standing
            }
            // Start new year's quota
            _world.CurrentQuota = _world.CurrentQuota.NextYear(currentYear, AnnualCopperQuota.CalculateRequiredCopperMg(currentYear));
        }
    }

    /// <summary>
    /// Handles monthly ideology scale updates.
    /// Called when the lunar month advances.
    /// </summary>
    private int _lastProcessedMonth = -1;
    private int _lastProcessedMonthYear = -1;

    private void ProcessMonthlyIdeologyUpdate()
    {
        int currentYear = _world.Clock.CurrentDate.Year;
        int currentMonth = _world.Clock.CurrentDate.Month;
        
        // Check if month has advanced (considering year rollover)
        if (currentYear == _lastProcessedMonthYear && currentMonth == _lastProcessedMonth)
        {
            return;
        }
        _lastProcessedMonthYear = currentYear;
        _lastProcessedMonth = currentMonth;

        // Calculate rice price from market data (copper_ingot price as proxy)
        // In a full implementation, this would come from actual rice market data
        int ricePriceMgPerShi = CalculateRicePriceMgPerShi();
        
        // Calculate silver scarcity index from silver stock vs demand
        int silverScarcityIndex = CalculateSilverScarcityIndex();

        // Update the ideology scale
        _world.WealthIdeology.Update(ricePriceMgPerShi, silverScarcityIndex);
    }

    /// <summary>
    /// Calculates rice price in mg copper per shi (石) from market data.
    /// Uses copper_ingot price as a proxy for grain prices.
    /// </summary>
    private int CalculateRicePriceMgPerShi()
    {
        // Average copper_ingot price across all ports as proxy for rice price
        long totalPrice = 0;
        int count = 0;
        
        foreach (var node in _world.Markets.Values)
        {
            // Use CopperMgPerWen as a proxy - higher copper price = more expensive grain
            // Convert to mg per shi (1 shi ≈ 66.6 kg, 1 wen ≈ 1/1000 tael)
            // Simplified: rice price ≈ CopperMgPerWen * 1000
            totalPrice += node.CopperMgPerWen * 1000;
            count++;
        }
        
        if (count == 0) return 2000; // Default
        
        return (int)(totalPrice / count);
    }

    /// <summary>
    /// Calculates silver scarcity index (0-1000) from silver stock vs demand.
    /// </summary>
    private int CalculateSilverScarcityIndex()
    {
        // Total silver in world
        long totalSilverMg = _world.AuditTotalSilverMg();
        
        // Estimate demand: base demand + number of houses * per-house demand
        long baseDemand = 1000000; // 1 kg base
        long perHouseDemand = 500000; // 500g per house
        long estimatedDemand = baseDemand + _world.Houses.Count * perHouseDemand;
        
        if (estimatedDemand == 0) return 0;
        
        // Scarcity = (demand - supply) / demand * 1000, clamped to [0, 1000]
        long scarcity = (estimatedDemand - totalSilverMg) * 1000 / estimatedDemand;
        return (int)Math.Clamp(scarcity, 0, 1000);
    }

    private StorageLocation? ResolveLocation(string id)
    {
        // A simple registry of known storage locations by id.
        // In a full implementation this would be a world-level location table.
        foreach (var ship in _world.Ships.Values)
        {
            if (ship.Hold.Id == id)
            {
                return ship.Hold;
            }
        }

        foreach (var house in _world.Houses.Values)
        {
            if (house.HomeWarehouse.Id == id)
            {
                return house.HomeWarehouse;
            }
        }

        return null;
    }

    /// <summary>
    /// Consumes copper from copper_ingot stacks at the given location.
    /// Returns the actual amount consumed (may be less than requested if insufficient stock).
    /// </summary>
    private long ConsumeCopperFromStacks(StorageLocation location, long targetMg)
    {
        long remaining = targetMg;
        foreach (var stackId in _world.Storage.GetStacksAt(location).OrderBy(id => id))
        {
            if (!_world.Stacks.TryGetValue(stackId, out var stack))
            {
                continue;
            }
            if (stack.Good.Value != "copper_ingot")
            {
                continue;
            }

            long available = stack.Quantity * stack.QualityBps / 10000;
            long toConsume = Math.Min(remaining, available);
            if (toConsume <= 0)
            {
                continue;
            }

            // Remove the physical quantity from the stack.
            long qtyToRemove = toConsume * 10000 / stack.QualityBps;
            stack.RemoveQuantity(qtyToRemove);
            if (stack.Quantity == 0)
            {
                _world.Storage.UnregisterStack(stackId);
                _world.Stacks.Remove(stackId);
            }

            remaining -= toConsume;
            if (remaining == 0)
            {
                break;
            }
        }
        return targetMg - remaining;
    }

    /// <summary>
    /// Consumes silver from silver lots at the given location.
    /// Returns the actual amount consumed (may be less than requested if insufficient stock).
    /// </summary>
    private long ConsumeSilverFromLots(StorageLocation location, long targetMg)
    {
        long remaining = targetMg;
        foreach (var lotId in _world.Storage.GetLotsAt(location).OrderBy(id => id))
        {
            if (!_world.Lots.TryGetValue(lotId, out var lot))
            {
                continue;
            }
            // Only consume from silver lots (silver purity > 0).
            if (lot.SilverPurity.Bps == 0)
            {
                continue;
            }

            long available = lot.Weight.Milligrams * lot.SilverPurity.Bps / 10000;
            long toConsume = Math.Min(remaining, available);
            if (toConsume <= 0)
            {
                continue;
            }

            // Remove the physical weight from the lot.
            long weightToRemove = toConsume * 10000 / lot.SilverPurity.Bps;
            lot.MutateWeight(new MassMg(lot.Weight.Milligrams - weightToRemove));
            if (lot.Weight.Milligrams == 0)
            {
                _world.Storage.UnregisterLot(lotId);
                _world.Lots.Remove(lotId);
            }

            remaining -= toConsume;
            if (remaining == 0)
            {
                break;
            }
        }
        return targetMg - remaining;
    }
}
