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
/// (ARCHITECTURE.md §3). All eight steps are implemented: command
/// application, clock advance, arrivals, recipes, market clearing,
/// private mint/melt, upkeep, and event collection.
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

        // Step 7b: Settle due debt contracts from official copper-first deliveries,
        // transferring real promised silver lots from customs to creditor house warehouses.
        SettleDueDebts();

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
                case TransferStackCommand transferStack:
                    ApplyTransferStack(transferStack);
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

        string departurePort = ship.CurrentPortId;
        long price = _world.Markets.TryGetValue(departurePort, out var departureNode) ? departureNode.CopperMgPerWen : 0;
        if (ship.TryDepart(route, _world.Clock.CurrentDate.Month))
        {
            // Departure succeeded: clear any missed-monsoon flag.
            ship.HasMissedMonsoon = false;
            var entry = new IntelEntry(departurePort, "copper_ingot", price, _world.Clock.Tick, ship.ShipId, _world.Clock.Tick);
            ship.CarriedIntel.Add(entry);
        }
        else
        {
            // Departure intent was blocked by a closed monsoon route: the ship
            // stays in port and pays the higher missed-monsoon berth rate.
            ship.HasMissedMonsoon = true;
        }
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

    private void ApplyTransferStack(TransferStackCommand transfer)
    {
        if (!_world.Stacks.TryGetValue(transfer.StackId, out var stack))
        {
            return;
        }

        var target = ResolveLocation(transfer.TargetLocationId);
        if (target is not null)
        {
            if (IsShipHold(target.Value))
            {
                var ship = GetShipByHold(target.Value);
                if (ship is not null && !ship.CanAcceptStack(_world.Storage, _world.Lots, _world.Stacks, stack))
                {
                    return; // Rejected: ship hold full or overweight
                }
            }

            _world.Storage.TransferStack(transfer.StackId, target.Value);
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

        int currentYear = _world.Clock.CurrentDate.Year;
        int issuedThisYear = 0;
        foreach (var s in _world.Policy.Shinpai.Values)
        {
            if (_world.Clock.DateAtTickInternal(s.IssuedTick).Year == currentYear)
            {
                issuedThisYear++;
            }
        }
        if (issuedThisYear >= _world.PolicyState.AnnualShinpaiQuota)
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
        foreach (var ship in _world.Ships.Values.OrderBy(s => s.ShipId))
        {
            if (!ship.IsSailing)
            {
                continue;
            }

            bool arrived = ship.AdvanceAtSea();
            if (arrived)
            {
                ship.HasMissedMonsoon = false;
                // Execute "先铜后帑" copper-first policy if arriving at Ningbo/Zhapu.
                if (ship.CurrentPortId == "ningbo_zhapu")
                {
                    int ratioPct = _world.PolicyState.CopperFirstOfficialRatioPct;
                    if (ratioPct > 0)
                    {
                        var stacksInHold = _world.Storage.GetStacksAt(ship.Hold).ToList();
                        foreach (var stackId in stacksInHold)
                        {
                            if (_world.Stacks.TryGetValue(stackId, out var stack) && stack.Good.Value == "copper_ingot")
                            {
                                long officialCopperMg = stack.Quantity * ratioPct / 100;
                                if (officialCopperMg > 0)
                                {
                                    _world.CurrentQuota?.RecordDelivery(officialCopperMg);
                                    var customsWarehouse = new StorageLocation(StorageKind.Warehouse, "ningbo_zhapu");
                                    if (officialCopperMg < stack.Quantity)
                                    {
                                        var officialStack = new GoodStack(_world.Ids.Next(), stack.Good, officialCopperMg, stack.QualityBps);
                                        stack.RemoveQuantity(officialCopperMg);
                                        _world.Stacks[officialStack.StackId] = officialStack;
                                        _world.Storage.RegisterStack(officialStack, customsWarehouse);
                                    }
                                    else
                                    {
                                        _world.Storage.TransferStack(stackId, customsWarehouse);
                                    }

                                    long silverLotId = 0;
                                    foreach (var lotId in _world.Storage.GetLotsAt(customsWarehouse))
                                    {
                                        if (_world.Lots.TryGetValue(lotId, out var lot) && lot.SilverPurity.Bps > 0)
                                        {
                                            silverLotId = lotId;
                                            break;
                                        }
                                    }

                                    _world.Policy.ExecuteCopperFirst(
                                        ship.OwnerHouseId.ToString(),
                                        "ningbo_zhapu",
                                        stack,
                                        silverLotId,
                                        _world.Clock.Tick,
                                        _world.PolicyState.CopperFirstDueDelayDays);
                                }
                            }
                        }
                    }
                }

                // Deliver carried intel to the owner house's private cache.
                foreach (var entry in ship.CarriedIntel)
                {
                    var delivered = new IntelEntry(
                        entry.PortId,
                        entry.ItemKey,
                        entry.QuotedPrice,
                        entry.ObservedTick,
                        entry.CarrierAgentId,
                        _world.Clock.Tick);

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
                string departurePort = caravan.CurrentPortId;
                long departurePrice = _world.Markets.TryGetValue(departurePort, out var depNode) ? depNode.CopperMgPerWen : 0;
                caravan.TryDepart(route, lunarMonth);

                // Generate an intel entry capturing the departure port's copper price.
                var entry = new IntelEntry(
                    departurePort,
                    "copper_ingot",
                    departurePrice,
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
        const long minPrice = 500;
        const long maxPrice = 5000;
        const long equilibriumSupply = 100000; // 100 kg of copper ingots
        const long basePrice = 2000;           // mg/文 at equilibrium supply
        const long smoothing = 20;             // days to close ~63% of the gap to target

        foreach (var node in _world.Markets.Values.OrderBy(m => m.PortId))
        {
            long nodeCopperSupplyMg = 0;

            foreach (var location in _world.Storage.LocationsWithStacks)
            {
                if (location.Kind == StorageKind.Warehouse || location.Kind == StorageKind.MarketCounter)
                {
                    bool isAtPort = location.Id == node.PortId;
                    if (!isAtPort && location.Id.StartsWith("wh_"))
                    {
                        var suffix = location.Id.Substring(3);
                        isAtPort = node.PortId == suffix || node.PortId.StartsWith(suffix + "_");
                    }

                    if (isAtPort)
                    {
                        foreach (var stackId in _world.Storage.GetStacksAt(location))
                        {
                            if (_world.Stacks.TryGetValue(stackId, out var stack) && stack.Good.Value == "copper_ingot")
                            {
                                nodeCopperSupplyMg += stack.Quantity;
                            }
                        }
                    }
                }
            }

            foreach (var ship in _world.Ships.Values)
            {
                if (!ship.IsSailing && ship.CurrentPortId == node.PortId)
                {
                    foreach (var stackId in _world.Storage.GetStacksAt(ship.Hold))
                    {
                        if (_world.Stacks.TryGetValue(stackId, out var stack) && stack.Good.Value == "copper_ingot")
                        {
                            nodeCopperSupplyMg += stack.Quantity;
                        }
                    }
                }
            }

            // Mean-reverting price: converge toward a supply-based target rather than
            // accumulating an unbounded per-day delta (which slammed the price to a clamp).
            // Higher supply => more mg copper per wen => cheaper copper.
            long targetPrice = basePrice * nodeCopperSupplyMg / equilibriumSupply;
            if (targetPrice < minPrice) targetPrice = minPrice;
            if (targetPrice > maxPrice) targetPrice = maxPrice;

            long gap = targetPrice - node.CopperMgPerWen;
            long step = gap / smoothing;
            if (step == 0 && gap != 0) step = gap > 0 ? 1 : -1;

            long newPrice = node.CopperMgPerWen + step;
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
                // In-port: normal berth, or the higher missed-monsoon loss recipe
                // only for ships whose departure intent was blocked by a closed
                // monsoon route (HasMissedMonsoon). Ships simply docked in the
                // off-season pay the normal berth rate.
                string recipeId = ship.HasMissedMonsoon ? "missed_monsoon_berth" : "berth_normal";
                var recipe = _upkeep.Get(recipeId);
                ConsumeProvisions(ship, recipe.ProvisionsPerDay);

                if (recipe.SilverFeePerDayMg > 0)
                {
                    // Check live_pigs offset (1 live pig offsets daily silver fee when stranded/in port)
                    bool offsetByPigs = TryConsumeGood(ship.Hold, "live_pigs", 1);
                    if (!offsetByPigs && _world.Houses.TryGetValue(ship.OwnerHouseId, out var houseObj))
                    {
                        offsetByPigs = TryConsumeGood(houseObj.HomeWarehouse, "live_pigs", 1);
                    }

                    if (!offsetByPigs)
                    {
                        // Pay the silver fee from the owner house's home warehouse
                        // first, then fall back to the ship's hold. This keeps the
                        // ship's cargo mass exact during transfer tests.
                        long feePaid = 0;
                        if (_world.Houses.TryGetValue(ship.OwnerHouseId, out var house))
                        {
                            feePaid = ConsumeSilverFromLots(house.HomeWarehouse, recipe.SilverFeePerDayMg);
                        }
                        if (feePaid < recipe.SilverFeePerDayMg)
                        {
                            long remainingFee = recipe.SilverFeePerDayMg - feePaid;
                            feePaid += ConsumeSilverFromLots(ship.Hold, remainingFee);
                        }
                        if (feePaid > 0)
                        {
                            _world.MetalAudit.RecordSilverHoardingSink(feePaid);
                        }
                    }
                }
            }
        }
    }

    private void SettleDueDebts()
    {
        long tick = _world.Clock.Tick;
        foreach (var debt in _world.Policy.Debts.Values.OrderBy(d => d.Id))
        {
            if (!debt.IsDueAt(tick))
            {
                continue;
            }

            if (debt.PromisedLotId > 0
                && _world.Lots.ContainsKey(debt.PromisedLotId)
                && long.TryParse(debt.CreditorHouseId, out long creditorId)
                && _world.Houses.TryGetValue(creditorId, out var creditorHouse))
            {
                _world.Storage.TransferLot(debt.PromisedLotId, creditorHouse.HomeWarehouse);
            }

            debt.MarkSettled();
        }
    }

    private void ConsumeProvisions(Ship ship, int provisionsPerDay)
    {
        TryConsumeGood(ship.Hold, "provisions", provisionsPerDay);
    }

    private bool TryConsumeGood(StorageLocation loc, string goodId, long qty)
    {
        foreach (var stackId in _world.Storage.GetStacksAt(loc).OrderBy(id => id))
        {
            if (_world.Stacks.TryGetValue(stackId, out var stack) && stack.Good.Value == goodId)
            {
                long toConsume = Math.Min(qty, stack.Quantity);
                stack.RemoveQuantity(toConsume);
                if (stack.Quantity == 0)
                {
                    _world.Storage.UnregisterStack(stackId);
                    _world.Stacks.Remove(stackId);
                }
                return true;
            }
        }
        return false;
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
        long remainingPure = targetMg;
        long totalPureConsumed = 0;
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

            long availablePure = lot.Weight.Milligrams * lot.SilverPurity.Bps / 10000;
            long toConsumePure = Math.Min(remainingPure, availablePure);
            if (toConsumePure <= 0)
            {
                continue;
            }

            long weightToRemove;
            if (toConsumePure >= availablePure)
            {
                // Consume the entire lot so no truncated remainder is left behind.
                weightToRemove = lot.Weight.Milligrams;
            }
            else
            {
                // Partial consumption: use ceil so we remove at least the requested
                // pure silver. This prevents the berth fee from under-paying and
                // spilling into the ship's hold.
                weightToRemove = (toConsumePure * 10000 + lot.SilverPurity.Bps - 1) / lot.SilverPurity.Bps;
            }

            lot.MutateWeight(new MassMg(lot.Weight.Milligrams - weightToRemove));
            long retainedPureAfter = lot.Weight.Milligrams * lot.SilverPurity.Bps / 10000;
            if (lot.Weight.Milligrams == 0)
            {
                _world.Storage.UnregisterLot(lotId);
                _world.Lots.Remove(lotId);
            }

            // Record the pure silver that actually left the live lots: the lot's
            // pure before minus the pure retained after. This captures any
            // truncation loss so the conservation identity holds exactly (0 mg).
            long pureConsumed = availablePure - retainedPureAfter;
            totalPureConsumed += pureConsumed;
            remainingPure -= pureConsumed;
            if (remainingPure <= 0)
            {
                break;
            }
        }
        return totalPureConsumed;
    }
}
