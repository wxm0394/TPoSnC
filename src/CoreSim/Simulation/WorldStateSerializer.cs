using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Campaign;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Intel;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Markets;
using SilverCopper.CoreSim.Navigation;
using SilverCopper.CoreSim.Policy;

namespace SilverCopper.CoreSim.Simulation;

/// <summary>
/// Deterministic JSON serialization of <see cref="WorldState"/> (ARCHITECTURE.md §3).
/// Pure BCL System.Text.Json, zero Godot dependencies. Serializes the command queue,
/// random stream state, intel cache, lot locations, contracts, the metal audit
/// ledger, campaign state, policy state, and resting order-book orders.
/// Deserialization rebuilds a fully functional WorldState.
/// </summary>
public static class WorldStateSerializer
{
    /// <summary>
    /// The current save format version. Bump when the DTO shape changes in a
    /// breaking way; <see cref="Deserialize"/> rejects unknown versions.
    /// </summary>
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>
    /// Serializes the world to a deterministic JSON string.
    /// </summary>
    public static string Serialize(WorldState world)
    {
        var dto = new WorldStateDto
        {
            Version = CurrentVersion,
            Tick = world.Clock.Tick,
            CurrentYear = world.Clock.CurrentDate.Year,
            CurrentMonth = world.Clock.CurrentDate.Month,
            CurrentIsLeap = world.Clock.CurrentDate.IsLeap,
            CurrentDay = world.Clock.CurrentDate.Day,
            NextId = world.Ids.Current,
            NextShinpaiId = world.Policy.Shinpai.Count == 0
                ? 1
                : world.Policy.Shinpai.Values.Max(s => s.Id) + 1,
            NextDebtId = world.Policy.Debts.Count == 0
                ? 1
                : world.Policy.Debts.Values.Max(d => d.Id) + 1,
            Houses = world.Houses.Values
                .OrderBy(h => h.HouseId)
                .Select(h => new HouseDto { HouseId = h.HouseId, Name = h.Name, WarehouseId = h.HomeWarehouse.Id })
                .ToList(),
            Ships = world.Ships.Values
                .OrderBy(s => s.ShipId)
                .Select(s => new ShipDto
                {
                    ShipId = s.ShipId,
                    Name = s.Name,
                    OwnerHouseId = s.OwnerHouseId,
                    HoldId = s.Hold.Id,
                    CurrentPortId = s.CurrentPortId,
                    CurrentEdgeId = s.CurrentEdge?.Id,
                    DaysAtSea = s.DaysAtSea,
                    GridSlots = s.GridSlots,
                    MaxCargoMassMg = s.MaxCargoMassMg,
                    CarriedIntel = s.CarriedIntel.OrderBy(e => e.PortId).ThenBy(e => e.ItemKey).Select(ToDto).ToList(),
                })
                .ToList(),
            Caravans = world.Caravans.Values
                .OrderBy(c => c.CaravanId)
                .Select(c => new CaravanDto
                {
                    CaravanId = c.CaravanId,
                    Name = c.Name,
                    CurrentPortId = c.CurrentPortId,
                    CurrentEdgeId = c.CurrentEdge?.Id,
                    DaysAtSea = c.DaysAtSea,
                    CarriedIntel = c.CarriedIntel.OrderBy(e => e.PortId).ThenBy(e => e.ItemKey).Select(ToDto).ToList(),
                })
                .ToList(),
            Lots = world.Lots.Values
                .OrderBy(l => l.LotId)
                .Select(l => new LotDto
                {
                    LotId = l.LotId,
                    Currency = l.Currency.Value,
                    WeightMg = l.Weight.Milligrams,
                    SilverPurityBps = l.SilverPurity.Bps,
                    CopperPurityBps = l.CopperPurity.Bps,
                    NominalCount = l.NominalValue.Count,
                    NominalCurrency = l.NominalValue.Currency.Value,
                    Appraisal = l.IntrinsicValue is { } a ? new AppraisalDto
                    {
                        MarketId = a.MarketId,
                        Tick = a.Tick,
                        NominalCount = a.Nominal.Count,
                        NominalCurrency = a.Nominal.Currency.Value,
                        IntrinsicCopperMg = a.IntrinsicCopperMass.Milligrams,
                        IntrinsicSilverMg = a.IntrinsicSilverMass.Milligrams,
                    } : null,
                })
                .ToList(),
            Stacks = world.Stacks.Values
                .OrderBy(st => st.StackId)
                .Select(st => new StackDto
                {
                    StackId = st.StackId,
                    Good = st.Good.Value,
                    Quantity = st.Quantity,
                    QualityBps = st.QualityBps,
                })
                .ToList(),
            LotLocations = world.Storage.LotLocations
                .OrderBy(kv => kv.Key)
                .Select(kv => new LocationDto { Id = kv.Key, Kind = (int)kv.Value.Kind, LocationId = kv.Value.Id })
                .ToList(),
            StackLocations = world.Storage.StackLocations
                .OrderBy(kv => kv.Key)
                .Select(kv => new LocationDto { Id = kv.Key, Kind = (int)kv.Value.Kind, LocationId = kv.Value.Id })
                .ToList(),
            Shinpai = world.Policy.Shinpai.Values
                .OrderBy(sp => sp.Id)
                .Select(sp => new ShinpaiDto
                {
                    Id = sp.Id,
                    HolderHouseId = sp.HolderHouseId,
                    ValidMonths = sp.ValidMonths,
                    IssuedTick = sp.IssuedTick,
                    ExpiresTick = sp.ExpiresTick,
                    IsRevoked = sp.IsRevoked,
                })
                .ToList(),
            Debts = world.Policy.Debts.Values
                .OrderBy(d => d.Id)
                .Select(d => new DebtDto
                {
                    Id = d.Id,
                    CreditorHouseId = d.CreditorHouseId,
                    DebtorOfficeId = d.DebtorOfficeId,
                    PromisedLotId = d.PromisedLotId,
                    DueTick = d.DueTick,
                    IsSettled = d.IsSettled,
                    IsOverdue = d.IsOverdue,
                })
                .ToList(),
            HouseIntel = world.HouseIntel
                .OrderBy(kv => kv.Key)
                .Select(kv => new HouseIntelDto
                {
                    HouseId = kv.Key,
                    Entries = kv.Value.Entries.Values.OrderBy(e => e.PortId).ThenBy(e => e.ItemKey).Select(ToDto).ToList(),
                })
                .ToList(),
            Markets = world.Markets.Values
                .OrderBy(m => m.PortId)
                .Select(m => new MarketDto
                {
                    PortId = m.PortId,
                    CopperMgPerWen = m.CopperMgPerWen,
                    Books = m.Goods
                        .OrderBy(g => g.Value)
                        .Select(g => new OrderBookDto
                        {
                            Good = g.Value,
                            Orders = m.BookFor(g).GetOrders()
                                .OrderBy(o => o.OrderId)
                                .Select(ToOrderDto)
                                .ToList(),
                        })
                        .Where(b => b.Orders.Count > 0)
                        .ToList(),
                })
                .ToList(),
            MetalAudit = new MetalAuditDto
            {
                CopperMeltFireLossMg = world.MetalAudit.CopperMeltFireLossMg,
                CopperMintLossMg = world.MetalAudit.CopperMintLossMg,
                CopperRemainderMg = world.MetalAudit.CopperRemainderMg,
                ExogenousCopperInflowMg = world.MetalAudit.ExogenousCopperInflowMg,
                ExogenousSilverInflowMg = world.MetalAudit.ExogenousSilverInflowMg,
                CopperConsumptionSinkMg = world.MetalAudit.CopperConsumptionSinkMg,
                SilverHoardingSinkMg = world.MetalAudit.SilverHoardingSinkMg,
            },
            ProductionRecipeLastRunTicks = world.Production.GetRuntimeState(),
            PlayerIdentity = world.PlayerIdentity is { } pi
                ? new PlayerIdentityDto { Id = pi.Id }
                : null,
            CurrentQuota = world.CurrentQuota is { } q
                ? new AnnualCopperQuotaDto
                {
                    Year = q.Year,
                    RequiredCopperMg = q.RequiredCopperMg,
                    DeliveredCopperMg = q.DeliveredCopperMg,
                    IsSettled = q.IsSettled,
                }
                : null,
            Reputation = new FourClassReputationDto
            {
                CurrentClass = (int)world.Reputation.CurrentClass,
                ReputationPoints = world.Reputation.ReputationPoints,
                TotalTradeVolumeMg = world.Reputation.TotalTradeVolumeMgLong,
                MemorialsSubmitted = world.Reputation.MemorialsSubmitted,
                CrisesResolved = world.Reputation.CrisesResolved,
            },
            WealthIdeology = new WealthIdeologyScaleDto
            {
                Value = world.WealthIdeology.Value,
                RicePriceMgPerShi = world.WealthIdeology.RicePriceMgPerShi,
                SilverScarcityIndex = world.WealthIdeology.SilverScarcityIndex,
            },
            PolicyState = new PolicyStateDto
            {
                AnnualShinpaiQuota = world.PolicyState.AnnualShinpaiQuota,
                NagasakiCopperExportCapMg = world.PolicyState.NagasakiCopperExportCapMg,
                RequireSeafoodBarterForCopper = world.PolicyState.RequireSeafoodBarterForCopper,
                CopperFirstOfficialRatioPct = world.PolicyState.CopperFirstOfficialRatioPct,
                CopperFirstDueDelayDays = world.PolicyState.CopperFirstDueDelayDays,
                JiangnanTradeFrictionBps = world.PolicyState.JiangnanTradeFrictionBps,
                SilkExportTaxBps = world.PolicyState.SilkExportTaxBps,
                QingStandardCashWeightMg = world.PolicyState.QingStandardCashWeightMg,
                PrivateMeltWedgeBpsOverride = world.PolicyState.PrivateMeltWedgeBpsOverride,
                PrivateMintWedgeBpsOverride = world.PolicyState.PrivateMintWedgeBpsOverride,
                GenrokuChoginSilverPurityBpsOverride = world.PolicyState.GenrokuChoginSilverPurityBpsOverride,
                HoeiSilverPurityBpsOverride = world.PolicyState.HoeiSilverPurityBpsOverride,
                HoeiCopperPurityBpsOverride = world.PolicyState.HoeiCopperPurityBpsOverride,
                QianlongTinBpsOverride = world.PolicyState.QianlongTinBpsOverride,
                QianlongPrivateMeltWedgeBpsOverride = world.PolicyState.QianlongPrivateMeltWedgeBpsOverride,
                AppliedEventIds = world.PolicyState.AppliedEventIds.OrderBy(id => id).ToList(),
            },
        };

        return JsonSerializer.Serialize(dto, Options);
    }

    /// <summary>
    /// Deserializes a world from a JSON string produced by <see cref="Serialize"/>.
    /// </summary>
    public static WorldState Deserialize(string json, LunarCalendar calendar, MonsoonGraph monsoon)
    {
        var dto = JsonSerializer.Deserialize<WorldStateDto>(json, Options)
            ?? throw new InvalidOperationException("Failed to deserialize WorldState.");

        if (dto.Version != CurrentVersion)
        {
            throw new InvalidOperationException(
                $"Unsupported save version {dto.Version}. This build reads version {CurrentVersion}.");
        }

        var clock = new LunarClock(calendar, dto.CurrentYear);
        // Rebuild the clock to the exact tick.
        while (clock.Tick < dto.Tick)
        {
            clock.AdvanceOneDay();
        }

        var world = new WorldState(clock, monsoon, historicalEvents: HistoricalEventCatalog.Load())
        {
            // Ids is recreated with the saved next-id.
        };

        // Rebuild the id allocator.
        var idsField = typeof(WorldState).GetProperty("Ids");
        // WorldIdAllocator is constructed in the WorldState ctor; we need to set its
        // internal counter. We do this by creating a fresh allocator and assigning.
        // Since Ids is get-only, we use reflection to set the backing field.
        var allocator = new WorldIdAllocator(dto.NextId);
        var idsProp = typeof(WorldState).GetProperty("Ids")!;
        var backingField = typeof(WorldState).GetField("<Ids>k__BackingField",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        backingField.SetValue(world, allocator);

        // Houses.
        foreach (var h in dto.Houses)
        {
            var wh = new StorageLocation(StorageKind.Warehouse, h.WarehouseId);
            world.Houses[h.HouseId] = new TradingHouse(h.HouseId, h.Name, wh);
        }

        // Ships.
        foreach (var s in dto.Ships)
        {
            var hold = new StorageLocation(StorageKind.ShipHold, s.HoldId);
            int gridSlots = s.GridSlots > 0 ? s.GridSlots : 20;
            long maxCargoMassMg = s.MaxCargoMassMg > 0 ? s.MaxCargoMassMg : 500000000;
            var ship = new Ship(s.ShipId, s.Name, s.OwnerHouseId, hold, s.CurrentPortId, gridSlots, maxCargoMassMg);
            MonsoonRoute? edge = null;
            if (s.CurrentEdgeId is not null)
            {
                edge = monsoon.Get(s.CurrentEdgeId);
            }
            ship.RestoreNavigation(edge, s.DaysAtSea);
            foreach (var intel in s.CarriedIntel)
            {
                ship.CarriedIntel.Add(FromDto(intel));
            }
            world.Ships[s.ShipId] = ship;
        }

        // Caravans.
        foreach (var c in dto.Caravans)
        {
            var hold = new StorageLocation(StorageKind.Warehouse, c.CurrentPortId);
            var caravan = new CaravanAgent(c.CaravanId, c.Name, hold, c.CurrentPortId);
            MonsoonRoute? edge = null;
            if (c.CurrentEdgeId is not null)
            {
                edge = monsoon.Get(c.CurrentEdgeId);
            }
            caravan.RestoreNavigation(edge, c.DaysAtSea);
            foreach (var intel in c.CarriedIntel)
            {
                caravan.CarriedIntel.Add(FromDto(intel));
            }
            world.Caravans[c.CaravanId] = caravan;
        }

        // Lots.
        foreach (var l in dto.Lots)
        {
            var lot = new CurrencyLot(
                l.LotId,
                new CurrencyId(l.Currency),
                new MassMg(l.WeightMg),
                new PurityBps(l.SilverPurityBps),
                new PurityBps(l.CopperPurityBps),
                new NominalAmount(new CurrencyId(l.NominalCurrency), l.NominalCount));
            if (l.Appraisal is { } a)
            {
                lot.SetAppraisal(new Appraisal(
                    a.MarketId,
                    a.Tick,
                    new NominalAmount(new CurrencyId(a.NominalCurrency), a.NominalCount),
                    new MassMg(a.IntrinsicCopperMg),
                    new MassMg(a.IntrinsicSilverMg)));
            }
            world.Lots[l.LotId] = lot;
        }

        // Stacks.
        foreach (var st in dto.Stacks)
        {
            world.Stacks[st.StackId] = new GoodStack(st.StackId, new GoodId(st.Good), st.Quantity, st.QualityBps);
        }

        // Storage locations.
        foreach (var loc in dto.LotLocations)
        {
            world.Storage.RegisterLot(world.Lots[loc.Id], new StorageLocation((StorageKind)loc.Kind, loc.LocationId));
        }
        foreach (var loc in dto.StackLocations)
        {
            world.Storage.RegisterStack(world.Stacks[loc.Id], new StorageLocation((StorageKind)loc.Kind, loc.LocationId));
        }

        // Shinpai.
        foreach (var sp in dto.Shinpai)
        {
            var shinpai = new Shinpai(sp.Id, sp.HolderHouseId, sp.ValidMonths, sp.IssuedTick);
            if (sp.IsRevoked)
            {
                shinpai.Revoke();
            }
            // Rebuild the internal dictionary via reflection since PolicyEngine
            // has no public add method.
            var shinpaiField = typeof(PolicyEngine).GetField("_shinpai",
                BindingFlags.Instance | BindingFlags.NonPublic)!;
            var dict = (Dictionary<long, Shinpai>)shinpaiField.GetValue(world.Policy)!;
            dict[sp.Id] = shinpai;
        }

        // Debts.
        foreach (var d in dto.Debts)
        {
            var debt = new DebtContract(d.Id, d.CreditorHouseId, d.DebtorOfficeId, d.PromisedLotId, d.DueTick);
            if (d.IsSettled) debt.MarkSettled();
            if (d.IsOverdue) debt.MarkOverdue();
            var debtField = typeof(PolicyEngine).GetField("_debts",
                BindingFlags.Instance | BindingFlags.NonPublic)!;
            var dict = (Dictionary<long, DebtContract>)debtField.GetValue(world.Policy)!;
            dict[d.Id] = debt;
        }

        // Restore the policy ID counters so newly issued shinpai/debts do not
        // collide with existing entries (determinism across save/load).
        var nextShinpaiField = typeof(PolicyEngine).GetField("_nextShinpaiId",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        nextShinpaiField.SetValue(world.Policy, dto.NextShinpaiId);
        var nextDebtField = typeof(PolicyEngine).GetField("_nextDebtId",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        nextDebtField.SetValue(world.Policy, dto.NextDebtId);

        // House intel.
        foreach (var hi in dto.HouseIntel)
        {
            var cache = world.IntelFor(long.Parse(hi.HouseId));
            foreach (var entry in hi.Entries)
            {
                cache.Deliver(FromDto(entry));
            }
        }

        // Markets.
        foreach (var m in dto.Markets)
        {
            var node = world.MarketFor(m.PortId);
            node.CopperMgPerWen = m.CopperMgPerWen;

            // Restore resting orders (currency delivery + barter) with their escrow
            // references so the order book is fully functional after load.
            foreach (var bookDto in m.Books)
            {
                var goodId = new GoodId(bookDto.Good);
                var orderBook = node.BookFor(goodId);
                foreach (var oDto in bookDto.Orders)
                {
                    var escrowLoc = new StorageLocation((StorageKind)oDto.EscrowKind, oDto.EscrowLocationId);
                    Order order;
                    if ((OrderType)oDto.Type == OrderType.CurrencyDelivery)
                    {
                        var price = new NominalAmount(new CurrencyId(oDto.PricePerUnitCurrency), oDto.PricePerUnitCount);
                        if ((OrderSide)oDto.Side == OrderSide.Buy)
                        {
                            var lot = world.Lots[oDto.EscrowedLotId!.Value];
                            order = CurrencyDeliveryOrder.Buy(
                                oDto.OrderId, oDto.OwnerHouseId, goodId, escrowLoc, oDto.PlacedTick,
                                lot, oDto.Quantity, price);
                        }
                        else
                        {
                            var stack = world.Stacks[oDto.EscrowedStackId!.Value];
                            order = CurrencyDeliveryOrder.Sell(
                                oDto.OrderId, oDto.OwnerHouseId, goodId, escrowLoc, oDto.PlacedTick,
                                stack, oDto.Quantity, price);
                        }
                    }
                    else
                    {
                        var stack = world.Stacks[oDto.EscrowedStackId!.Value];
                        var wantsGood = new GoodId(oDto.WantsGood!);
                        var numeraire = new CurrencyId(oDto.Numeraire!);
                        order = BarterOrder.Create(
                            oDto.OrderId, oDto.OwnerHouseId, (OrderSide)oDto.Side, goodId, escrowLoc,
                            oDto.PlacedTick, stack, wantsGood, oDto.WantsQuantity!.Value, numeraire,
                            oDto.NumerairePerUnit!.Value);
                    }

                    if (oDto.IsFilled) order.MarkFilled();
                    if (oDto.IsCancelled) order.Cancel();
                    orderBook.AddOrder(order);
                }
            }
        }

        // Metal audit.
        world.MetalAudit.Restore(
            dto.MetalAudit.CopperMeltFireLossMg,
            dto.MetalAudit.CopperMintLossMg,
            dto.MetalAudit.CopperRemainderMg,
            dto.MetalAudit.ExogenousCopperInflowMg,
            dto.MetalAudit.ExogenousSilverInflowMg,
            dto.MetalAudit.CopperConsumptionSinkMg,
            dto.MetalAudit.SilverHoardingSinkMg);

        // Production recipe runtime state (last run ticks).
        if (dto.ProductionRecipeLastRunTicks is not null)
        {
            world.Production.RestoreRuntimeState(dto.ProductionRecipeLastRunTicks);
        }

        // Campaign state.
        if (dto.PlayerIdentity is { } pi)
        {
            world.PlayerIdentity = PlayerIdentityCatalog.Get(pi.Id);
        }

        if (dto.CurrentQuota is { } q)
        {
            var quota = new AnnualCopperQuota(q.Year, q.RequiredCopperMg);
            SetProperty(quota, nameof(AnnualCopperQuota.DeliveredCopperMg), q.DeliveredCopperMg);
            SetProperty(quota, nameof(AnnualCopperQuota.IsSettled), q.IsSettled);
            world.CurrentQuota = quota;
        }

        if (dto.Reputation is { } r)
        {
            SetProperty(world.Reputation, nameof(FourClassReputation.CurrentClass), (ReputationClass)r.CurrentClass);
            SetProperty(world.Reputation, nameof(FourClassReputation.ReputationPoints), r.ReputationPoints);
            SetProperty(world.Reputation, nameof(FourClassReputation.TotalTradeVolumeMgLong), r.TotalTradeVolumeMg);
            SetProperty(world.Reputation, nameof(FourClassReputation.MemorialsSubmitted), r.MemorialsSubmitted);
            SetProperty(world.Reputation, nameof(FourClassReputation.CrisesResolved), r.CrisesResolved);
        }

        if (dto.WealthIdeology is { } w)
        {
            SetProperty(world.WealthIdeology, nameof(WealthIdeologyScale.Value), w.Value);
            SetProperty(world.WealthIdeology, nameof(WealthIdeologyScale.RicePriceMgPerShi), w.RicePriceMgPerShi);
            SetProperty(world.WealthIdeology, nameof(WealthIdeologyScale.SilverScarcityIndex), w.SilverScarcityIndex);
        }

        if (dto.PolicyState is { } ps)
        {
            world.PolicyState.AnnualShinpaiQuota = ps.AnnualShinpaiQuota;
            world.PolicyState.NagasakiCopperExportCapMg = ps.NagasakiCopperExportCapMg;
            world.PolicyState.RequireSeafoodBarterForCopper = ps.RequireSeafoodBarterForCopper;
            world.PolicyState.CopperFirstOfficialRatioPct = ps.CopperFirstOfficialRatioPct;
            world.PolicyState.CopperFirstDueDelayDays = ps.CopperFirstDueDelayDays;
            world.PolicyState.JiangnanTradeFrictionBps = ps.JiangnanTradeFrictionBps;
            world.PolicyState.SilkExportTaxBps = ps.SilkExportTaxBps;
            world.PolicyState.QingStandardCashWeightMg = ps.QingStandardCashWeightMg;
            world.PolicyState.PrivateMeltWedgeBpsOverride = ps.PrivateMeltWedgeBpsOverride;
            world.PolicyState.PrivateMintWedgeBpsOverride = ps.PrivateMintWedgeBpsOverride;
            world.PolicyState.GenrokuChoginSilverPurityBpsOverride = ps.GenrokuChoginSilverPurityBpsOverride;
            world.PolicyState.HoeiSilverPurityBpsOverride = ps.HoeiSilverPurityBpsOverride;
            world.PolicyState.HoeiCopperPurityBpsOverride = ps.HoeiCopperPurityBpsOverride;
            world.PolicyState.QianlongTinBpsOverride = ps.QianlongTinBpsOverride;
            world.PolicyState.QianlongPrivateMeltWedgeBpsOverride = ps.QianlongPrivateMeltWedgeBpsOverride;
            world.PolicyState.AppliedEventIds.Clear();
            foreach (var id in ps.AppliedEventIds)
            {
                world.PolicyState.AppliedEventIds.Add(id);
            }
        }

        return world;
    }

    /// <summary>
    /// Computes a deterministic hash of the world state. Two worlds with identical
    /// state produce identical hashes; any divergence changes the hash.
    /// </summary>
    public static string ComputeStateHash(WorldState world)
    {
        string json = Serialize(world);
        byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(bytes);
    }

    private static IntelEntryDto ToDto(IntelEntry e) => new()
    {
        PortId = e.PortId,
        ItemKey = e.ItemKey,
        QuotedPrice = e.QuotedPrice,
        ObservedTick = e.ObservedTick,
        CarrierAgentId = e.CarrierAgentId,
        DeliveredTick = e.DeliveredTick,
    };

    private static IntelEntry FromDto(IntelEntryDto d) => new(
        d.PortId,
        d.ItemKey,
        d.QuotedPrice,
        d.ObservedTick,
        d.CarrierAgentId,
        d.DeliveredTick);

    private static OrderDto ToOrderDto(Order o)
    {
        var dto = new OrderDto
        {
            OrderId = o.OrderId,
            OwnerHouseId = o.OwnerHouseId,
            Side = (int)o.Side,
            Type = (int)o.Type,
            Good = o.Good.Value,
            EscrowKind = (int)o.EscrowLocation.Kind,
            EscrowLocationId = o.EscrowLocation.Id,
            PlacedTick = o.PlacedTick,
            IsFilled = o.IsFilled,
            IsCancelled = o.IsCancelled,
        };

        if (o is CurrencyDeliveryOrder cdo)
        {
            dto.EscrowedLotId = cdo.EscrowedLot?.LotId;
            dto.EscrowedStackId = cdo.EscrowedStack?.StackId;
            dto.Quantity = cdo.Quantity;
            dto.PricePerUnitCount = cdo.PricePerUnit.Count;
            dto.PricePerUnitCurrency = cdo.PricePerUnit.Currency.Value;
        }
        else if (o is BarterOrder bo)
        {
            dto.EscrowedStackId = bo.EscrowedStack.StackId;
            dto.WantsGood = bo.WantsGood.Value;
            dto.WantsQuantity = bo.WantsQuantity;
            dto.Numeraire = bo.Numeraire.Value;
            dto.NumerairePerUnit = bo.NumerairePerUnit;
        }

        return dto;
    }

    /// <summary>
    /// Sets a property that has a private setter (or a get-only auto-property backing
    /// field) via reflection, used to restore immutable campaign/policy state.
    /// </summary>
    private static void SetProperty<T>(object target, string propertyName, T value)
    {
        var prop = target.GetType().GetProperty(propertyName,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (prop is not null && prop.CanWrite)
        {
            prop.SetValue(target, value);
            return;
        }

        var backingField = target.GetType().GetField($"<{propertyName}>k__BackingField",
            BindingFlags.Instance | BindingFlags.NonPublic);
        backingField?.SetValue(target, value);
    }

    // ---- DTOs ----

    private sealed class WorldStateDto
    {
        public int Version { get; set; } = CurrentVersion;
        public long Tick { get; set; }
        public int CurrentYear { get; set; }
        public int CurrentMonth { get; set; }
        public bool CurrentIsLeap { get; set; }
        public int CurrentDay { get; set; }
        public long NextId { get; set; }
        public long NextShinpaiId { get; set; }
        public long NextDebtId { get; set; }
        public List<HouseDto> Houses { get; set; } = new();
        public List<ShipDto> Ships { get; set; } = new();
        public List<CaravanDto> Caravans { get; set; } = new();
        public List<LotDto> Lots { get; set; } = new();
        public List<StackDto> Stacks { get; set; } = new();
        public List<LocationDto> LotLocations { get; set; } = new();
        public List<LocationDto> StackLocations { get; set; } = new();
        public List<ShinpaiDto> Shinpai { get; set; } = new();
        public List<DebtDto> Debts { get; set; } = new();
        public List<HouseIntelDto> HouseIntel { get; set; } = new();
        public List<MarketDto> Markets { get; set; } = new();
        public MetalAuditDto MetalAudit { get; set; } = new();
        public Dictionary<string, long> ProductionRecipeLastRunTicks { get; set; } = new();
        public PlayerIdentityDto? PlayerIdentity { get; set; }
        public AnnualCopperQuotaDto? CurrentQuota { get; set; }
        public FourClassReputationDto? Reputation { get; set; }
        public WealthIdeologyScaleDto? WealthIdeology { get; set; }
        public PolicyStateDto? PolicyState { get; set; }
    }

    private sealed class HouseDto
    {
        public long HouseId { get; set; }
        public string Name { get; set; } = "";
        public string WarehouseId { get; set; } = "";
    }

    private sealed class ShipDto
    {
        public long ShipId { get; set; }
        public string Name { get; set; } = "";
        public long OwnerHouseId { get; set; }
        public string HoldId { get; set; } = "";
        public string CurrentPortId { get; set; } = "";
        public string? CurrentEdgeId { get; set; }
        public int DaysAtSea { get; set; }
        public int GridSlots { get; set; }
        public long MaxCargoMassMg { get; set; }
        public List<IntelEntryDto> CarriedIntel { get; set; } = new();
    }

    private sealed class CaravanDto
    {
        public long CaravanId { get; set; }
        public string Name { get; set; } = "";
        public string CurrentPortId { get; set; } = "";
        public string? CurrentEdgeId { get; set; }
        public int DaysAtSea { get; set; }
        public List<IntelEntryDto> CarriedIntel { get; set; } = new();
    }

    private sealed class LotDto
    {
        public long LotId { get; set; }
        public string Currency { get; set; } = "";
        public long WeightMg { get; set; }
        public int SilverPurityBps { get; set; }
        public int CopperPurityBps { get; set; }
        public long NominalCount { get; set; }
        public string NominalCurrency { get; set; } = "";
        public AppraisalDto? Appraisal { get; set; }
    }

    private sealed class AppraisalDto
    {
        public string MarketId { get; set; } = "";
        public long Tick { get; set; }
        public long NominalCount { get; set; }
        public string NominalCurrency { get; set; } = "";
        public long IntrinsicCopperMg { get; set; }
        public long IntrinsicSilverMg { get; set; }
    }

    private sealed class StackDto
    {
        public long StackId { get; set; }
        public string Good { get; set; } = "";
        public long Quantity { get; set; }
        public int QualityBps { get; set; }
    }

    private sealed class LocationDto
    {
        public long Id { get; set; }
        public int Kind { get; set; }
        public string LocationId { get; set; } = "";
    }

    private sealed class ShinpaiDto
    {
        public long Id { get; set; }
        public string HolderHouseId { get; set; } = "";
        public int ValidMonths { get; set; }
        public long IssuedTick { get; set; }
        public long ExpiresTick { get; set; }
        public bool IsRevoked { get; set; }
    }

    private sealed class DebtDto
    {
        public long Id { get; set; }
        public string CreditorHouseId { get; set; } = "";
        public string DebtorOfficeId { get; set; } = "";
        public long PromisedLotId { get; set; }
        public long DueTick { get; set; }
        public bool IsSettled { get; set; }
        public bool IsOverdue { get; set; }
    }

    private sealed class HouseIntelDto
    {
        public string HouseId { get; set; } = "";
        public List<IntelEntryDto> Entries { get; set; } = new();
    }

    private sealed class IntelEntryDto
    {
        public string PortId { get; set; } = "";
        public string ItemKey { get; set; } = "";
        public long QuotedPrice { get; set; }
        public long ObservedTick { get; set; }
        public long CarrierAgentId { get; set; }
        public long DeliveredTick { get; set; }
    }

    private sealed class MarketDto
    {
        public string PortId { get; set; } = "";
        public long CopperMgPerWen { get; set; }
        public List<OrderBookDto> Books { get; set; } = new();
    }

    private sealed class OrderBookDto
    {
        public string Good { get; set; } = "";
        public List<OrderDto> Orders { get; set; } = new();
    }

    private sealed class OrderDto
    {
        public long OrderId { get; set; }
        public long OwnerHouseId { get; set; }
        public int Side { get; set; }
        public int Type { get; set; }
        public string Good { get; set; } = "";
        public int EscrowKind { get; set; }
        public string EscrowLocationId { get; set; } = "";
        public long PlacedTick { get; set; }
        public bool IsFilled { get; set; }
        public bool IsCancelled { get; set; }
        public long? EscrowedLotId { get; set; }
        public long? EscrowedStackId { get; set; }
        public long Quantity { get; set; }
        public long PricePerUnitCount { get; set; }
        public string PricePerUnitCurrency { get; set; } = "";
        public string? WantsGood { get; set; }
        public long? WantsQuantity { get; set; }
        public string? Numeraire { get; set; }
        public long? NumerairePerUnit { get; set; }
    }

    private sealed class MetalAuditDto
    {
        public long CopperMeltFireLossMg { get; set; }
        public long CopperMintLossMg { get; set; }
        public long CopperRemainderMg { get; set; }
        public long ExogenousCopperInflowMg { get; set; }
        public long ExogenousSilverInflowMg { get; set; }
        public long CopperConsumptionSinkMg { get; set; }
        public long SilverHoardingSinkMg { get; set; }
    }

    private sealed class PlayerIdentityDto
    {
        public string Id { get; set; } = "";
    }

    private sealed class AnnualCopperQuotaDto
    {
        public int Year { get; set; }
        public long RequiredCopperMg { get; set; }
        public long DeliveredCopperMg { get; set; }
        public bool IsSettled { get; set; }
    }

    private sealed class FourClassReputationDto
    {
        public int CurrentClass { get; set; }
        public long ReputationPoints { get; set; }
        public long TotalTradeVolumeMg { get; set; }
        public int MemorialsSubmitted { get; set; }
        public int CrisesResolved { get; set; }
    }

    private sealed class WealthIdeologyScaleDto
    {
        public int Value { get; set; }
        public int RicePriceMgPerShi { get; set; }
        public int SilverScarcityIndex { get; set; }
    }

    private sealed class PolicyStateDto
    {
        public int AnnualShinpaiQuota { get; set; }
        public long NagasakiCopperExportCapMg { get; set; }
        public bool RequireSeafoodBarterForCopper { get; set; }
        public int CopperFirstOfficialRatioPct { get; set; }
        public int CopperFirstDueDelayDays { get; set; }
        public int JiangnanTradeFrictionBps { get; set; }
        public int SilkExportTaxBps { get; set; }
        public int QingStandardCashWeightMg { get; set; }
        public int PrivateMeltWedgeBpsOverride { get; set; }
        public int PrivateMintWedgeBpsOverride { get; set; }
        public int GenrokuChoginSilverPurityBpsOverride { get; set; }
        public int HoeiSilverPurityBpsOverride { get; set; }
        public int HoeiCopperPurityBpsOverride { get; set; }
        public int QianlongTinBpsOverride { get; set; }
        public int QianlongPrivateMeltWedgeBpsOverride { get; set; }
        public List<string> AppliedEventIds { get; set; } = new();
    }
}
