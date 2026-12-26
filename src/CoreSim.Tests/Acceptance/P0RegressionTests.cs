using System;
using System.Collections.Generic;
using System.Linq;
using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Campaign;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Markets;
using SilverCopper.CoreSim.Navigation;
using SilverCopper.CoreSim.Policy;
using SilverCopper.CoreSim.Recipes;
using SilverCopper.CoreSim.Simulation;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Acceptance;

/// <summary>
/// P0-3 回归测试：部分成交、订单簿托管、存档往返、50年续跑一致性。
/// 对应 P0 修复清单中的 10 项回归测试要求。
/// </summary>
public class P0RegressionTests
{
    private static readonly CurrencyId QingWenyin = new("qing_wenyin");
    private static readonly CurrencyId Huangqian = new("qing_zhizhi_huangqian");
    private static readonly GoodId RawSilk = new("raw_silk");
    private static readonly GoodId CopperIngot = new("copper_ingot");

    // ---------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------

    private static (WorldState World, DayTickEngine Engine, TradingHouse House1, TradingHouse House2) BuildWorld(int startYear = 1645)
    {
        var cal = LunarCalendar.Load();
        var clock = new LunarClock(cal, startYear);
        var monsoon = MonsoonGraph.Load();
        var upkeep = UpkeepCatalog.Load();
        var ports = PortCatalog.Load();

        var world = new WorldState(clock, monsoon);

        var house1 = new TradingHouse(
            world.Ids.Next(),
            "House1",
            new StorageLocation(StorageKind.Warehouse, "wh_house1"));
        world.Houses[house1.HouseId] = house1;

        var house2 = new TradingHouse(
            world.Ids.Next(),
            "House2",
            new StorageLocation(StorageKind.Warehouse, "wh_house2"));
        world.Houses[house2.HouseId] = house2;

        var engine = new DayTickEngine(world, upkeep, ports);
        return (world, engine, house1, house2);
    }

    private static CurrencyLot CreateSilverLot(WorldState world, long massMg, long nominalCount)
    {
        var lot = new CurrencyLot(
            world.Ids.Next(),
            QingWenyin,
            new MassMg(massMg),
            new PurityBps(9350),
            new PurityBps(650),
            new NominalAmount(QingWenyin, nominalCount));
        world.Lots[lot.LotId] = lot;
        return lot;
    }

    private static GoodStack CreateSilkStack(WorldState world, long quantity)
    {
        var stack = new GoodStack(world.Ids.Next(), RawSilk, quantity);
        world.Stacks[stack.StackId] = stack;
        return stack;
    }

    private static MarketNode GetNingboMarket(WorldState world)
    {
        return world.MarketFor("ningbo_zhapu");
    }

    // ---------------------------------------------------------------------
    // 1. Partial fill lot splitting accuracy (no lost copper/silver mass)
    // ---------------------------------------------------------------------

    [Fact]
    public void PartialFill_LotSplitting_PreservesTotalMass()
    {
        var (world, _, house1, house2) = BuildWorld();

        // House1 (buyer) puts a 100,000 mg silver lot in escrow for 100 raw_silk
        var silverLot = CreateSilverLot(world, 100000, 100);
        var escrowBuy = new StorageLocation(StorageKind.MarketCounter, "escrow_buy_partial");
        world.Storage.RegisterLot(silverLot, escrowBuy);

        // House2 (seller) puts 40 raw_silk in escrow
        var silkStack = CreateSilkStack(world, 40);
        var escrowSell = new StorageLocation(StorageKind.MarketCounter, "escrow_sell_partial");
        world.Storage.RegisterStack(silkStack, escrowSell);

        var buyOrder = CurrencyDeliveryOrder.Buy(
            world.Ids.Next(),
            house1.HouseId,
            RawSilk,
            escrowBuy,
            world.Clock.Tick,
            silverLot,
            100,
            new NominalAmount(QingWenyin, 1));

        var sellOrder = CurrencyDeliveryOrder.Sell(
            world.Ids.Next(),
            house2.HouseId,
            RawSilk,
            escrowSell,
            world.Clock.Tick,
            silkStack,
            40,
            new NominalAmount(QingWenyin, 1));

        var node = GetNingboMarket(world);
        var book = node.BookFor(RawSilk);
        book.AddOrder(buyOrder);
        book.AddOrder(sellOrder);

        var trades = book.Clear(world.Storage, world.Lots, world.Stacks, world.Ids);

        Assert.Single(trades);
        Assert.Equal(40, trades[0].Quantity);

        // The original lot should be split: 40,000 mg transferred to seller, 60,000 mg remains in escrow
        var originalLotId = silverLot.LotId;
        var allLots = world.Lots.Values.Where(l => l.Currency == QingWenyin).ToList();

        // Find the two resulting lots (original + remainder)
        var transferredLot = allLots.FirstOrDefault(l => l.LotId != originalLotId && world.Storage.GetLotLocation(l.LotId).Kind == StorageKind.Warehouse);
        var remainderLot = allLots.FirstOrDefault(l => l.LotId != originalLotId && world.Storage.GetLotLocation(l.LotId).Kind == StorageKind.MarketCounter);

        Assert.NotNull(transferredLot);
        Assert.NotNull(remainderLot);

        long totalMassAfter = transferredLot!.Weight.Milligrams + remainderLot!.Weight.Milligrams;
        Assert.Equal(100000, totalMassAfter); // No mass lost in split

        // Verify nominal values also split proportionally
        long totalNominalAfter = transferredLot.NominalValue.Count + remainderLot.NominalValue.Count;
        Assert.Equal(100, totalNominalAfter);
    }

    // ---------------------------------------------------------------------
    // 2. Stack quantity reduction accuracy during partial fills
    // ---------------------------------------------------------------------

    [Fact]
    public void PartialFill_StackQuantityReduction_Accurate()
    {
        var (world, _, house1, house2) = BuildWorld();

        // House1 (buyer) puts silver lot in escrow for 30 raw_silk
        var silverLot = CreateSilverLot(world, 30000, 30);
        var escrowBuy = new StorageLocation(StorageKind.MarketCounter, "escrow_buy_stack");
        world.Storage.RegisterLot(silverLot, escrowBuy);

        // House2 (seller) puts 100 raw_silk in escrow
        var silkStack = CreateSilkStack(world, 100);
        var escrowSell = new StorageLocation(StorageKind.MarketCounter, "escrow_sell_stack");
        world.Storage.RegisterStack(silkStack, escrowSell);

        var buyOrder = CurrencyDeliveryOrder.Buy(
            world.Ids.Next(),
            house1.HouseId,
            RawSilk,
            escrowBuy,
            world.Clock.Tick,
            silverLot,
            30,
            new NominalAmount(QingWenyin, 1));

        var sellOrder = CurrencyDeliveryOrder.Sell(
            world.Ids.Next(),
            house2.HouseId,
            RawSilk,
            escrowSell,
            world.Clock.Tick,
            silkStack,
            100,
            new NominalAmount(QingWenyin, 1));

        var node = GetNingboMarket(world);
        var book = node.BookFor(RawSilk);
        book.AddOrder(buyOrder);
        book.AddOrder(sellOrder);

        var trades = book.Clear(world.Storage, world.Lots, world.Stacks, world.Ids);

        Assert.Single(trades);
        Assert.Equal(30, trades[0].Quantity);

        // Seller's original escrowed stack should be reduced from 100 to 70
        Assert.Equal(70, silkStack.Quantity);

        // Buyer should receive a new stack of 30 in their warehouse
        var buyerWarehouse = new StorageLocation(StorageKind.Warehouse, $"wh_{house1.HouseId}");
        var buyerStacks = world.Stacks.Values
            .Where(s => s.Good == RawSilk && world.Storage.GetStackLocation(s.StackId) == buyerWarehouse)
            .ToList();

        Assert.Single(buyerStacks);
        Assert.Equal(30, buyerStacks[0].Quantity);

        // Total silk quantity across all stacks = 70 (seller remainder) + 30 (buyer new) = 100
        long totalSilk = world.Stacks.Values.Where(s => s.Good == RawSilk).Sum(s => s.Quantity);
        Assert.Equal(100, totalSilk);
    }

    // ---------------------------------------------------------------------
    // 3. Order price improvement execution (resting sell order price applied)
    // ---------------------------------------------------------------------

    [Fact]
    public void OrderPriceImprovement_AppliesRestingSellPrice()
    {
        var (world, _, house1, house2) = BuildWorld();

        // House2 places a SELL order FIRST at 10 wen/unit (resting order)
        var silkStack = CreateSilkStack(world, 50);
        var escrowSell = new StorageLocation(StorageKind.MarketCounter, "escrow_sell_priceimp");
        world.Storage.RegisterStack(silkStack, escrowSell);

        var sellOrder = CurrencyDeliveryOrder.Sell(
            world.Ids.Next(),
            house2.HouseId,
            RawSilk,
            escrowSell,
            world.Clock.Tick,
            silkStack,
            50,
            new NominalAmount(QingWenyin, 10)); // Resting sell at 10 wen

        // House1 places a BUY order SECOND at 15 wen/unit (crosses with price improvement)
        var silverLot = CreateSilverLot(world, 50000, 500);
        var escrowBuy = new StorageLocation(StorageKind.MarketCounter, "escrow_buy_priceimp");
        world.Storage.RegisterLot(silverLot, escrowBuy);

        var buyOrder = CurrencyDeliveryOrder.Buy(
            world.Ids.Next(),
            house1.HouseId,
            RawSilk,
            escrowBuy,
            world.Clock.Tick,
            silverLot,
            50,
            new NominalAmount(QingWenyin, 15)); // Aggressive buy at 15 wen

        var node = GetNingboMarket(world);
        var book = node.BookFor(RawSilk);
        book.AddOrder(sellOrder); // Sell order added first (resting)
        book.AddOrder(buyOrder);  // Buy order added second (aggressive)

        var trades = book.Clear(world.Storage, world.Lots, world.Stacks, world.Ids);

        Assert.Single(trades);
        var trade = trades[0];

        // Trade should execute at RESTING SELL PRICE (10 wen), not aggressive buy price (15 wen)
        Assert.Equal(10, trade.PricePerUnit!.Value.Count);
        Assert.Equal(50, trade.Quantity);

        // Payment = 50 * 10 = 500 wen (not 50 * 15 = 750)
        var transferredLot = world.Lots.Values
            .First(l => l.Currency == QingWenyin && world.Storage.GetLotLocation(l.LotId).Kind == StorageKind.Warehouse);
        Assert.Equal(500, transferredLot.NominalValue.Count);
    }

    // ---------------------------------------------------------------------
    // 4. Integer math accuracy for payment calculations
    // ---------------------------------------------------------------------

    [Fact]
    public void PaymentCalculation_IntegerMathExactness()
    {
        var (world, _, house1, house2) = BuildWorld();

        // Trade quantity 33, settlement price 7 wen -> exact payment 231
        var silkStack = CreateSilkStack(world, 33);
        var escrowSell = new StorageLocation(StorageKind.MarketCounter, "escrow_sell_intmath");
        world.Storage.RegisterStack(silkStack, escrowSell);

        var sellOrder = CurrencyDeliveryOrder.Sell(
            world.Ids.Next(),
            house2.HouseId,
            RawSilk,
            escrowSell,
            world.Clock.Tick,
            silkStack,
            33,
            new NominalAmount(QingWenyin, 7));

        var silverLot = CreateSilverLot(world, 33000, 231);
        var escrowBuy = new StorageLocation(StorageKind.MarketCounter, "escrow_buy_intmath");
        world.Storage.RegisterLot(silverLot, escrowBuy);

        var buyOrder = CurrencyDeliveryOrder.Buy(
            world.Ids.Next(),
            house1.HouseId,
            RawSilk,
            escrowBuy,
            world.Clock.Tick,
            silverLot,
            33,
            new NominalAmount(QingWenyin, 7));

        var node = GetNingboMarket(world);
        var book = node.BookFor(RawSilk);
        book.AddOrder(sellOrder);
        book.AddOrder(buyOrder);

        var trades = book.Clear(world.Storage, world.Lots, world.Stacks, world.Ids);

        Assert.Single(trades);
        var trade = trades[0];

        // Exact integer math: 33 * 7 = 231
        Assert.Equal(231, trade.PricePerUnit!.Value.Count * trade.Quantity);

        // The transferred lot should have exact nominal value 231
        var transferredLot = world.Lots.Values
            .First(l => l.Currency == QingWenyin && world.Storage.GetLotLocation(l.LotId).Kind == StorageKind.Warehouse);
        Assert.Equal(231, transferredLot.NominalValue.Count);

        // Weight should also be exact: 33 * 1000 = 33000 mg (assuming 1000 mg per unit nominal)
        Assert.Equal(33000, transferredLot.Weight.Milligrams);
    }

    // ---------------------------------------------------------------------
    // 5. Save/load versioning rejection test
    // ---------------------------------------------------------------------

    [Fact]
    public void SaveLoad_VersionMismatch_ThrowsInvalidOperationException()
    {
        var (world, _, _, _) = BuildWorld();

        string json = WorldStateSerializer.Serialize(world);

        // Modify version from 1 to 999
        var modifiedJson = json.Replace("\"version\":1", "\"version\":999");

        var cal = LunarCalendar.Load();
        var monsoon = MonsoonGraph.Load();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WorldStateSerializer.Deserialize(modifiedJson, cal, monsoon));

        Assert.Contains("Unsupported save version", ex.Message);
        Assert.Contains("999", ex.Message);
    }

    // ---------------------------------------------------------------------
    // 6. Save/load campaign state roundtrip
    // ---------------------------------------------------------------------

    [Fact]
    public void SaveLoad_CampaignState_Roundtrip()
    {
        var (world, _, _, _) = BuildWorld(1665);

        // Set player identity to Imperial Merchant
        world.PlayerIdentity = PlayerIdentityCatalog.ImperialMerchant;

        // Set annual copper quota: year 1665, required 500000 mg, delivered 120000 mg
        var quota = new AnnualCopperQuota(1665, 500000);
        quota.RecordDelivery(120000);
        world.CurrentQuota = quota;

        // Record trade points in FourClassReputation
        var reputation = world.Reputation;
        reputation.RecordTrade(250000); // 250,000 mg trade volume
        reputation.RecordMemorial();
        reputation.RecordCrisisResolved();

        // Serialize and deserialize
        string json = WorldStateSerializer.Serialize(world);
        var cal = LunarCalendar.Load();
        var monsoon = MonsoonGraph.Load();
        var loaded = WorldStateSerializer.Deserialize(json, cal, monsoon);

        // Verify PlayerIdentity
        Assert.NotNull(loaded.PlayerIdentity);
        Assert.Equal("imperial_merchant", loaded.PlayerIdentity.Id);
        Assert.Equal("内务府官商", loaded.PlayerIdentity.Name);
        Assert.True(loaded.PlayerIdentity.CanAccessNagasakiDirectly);
        Assert.True(loaded.PlayerIdentity.MustMeetAnnualCopperQuota);

        // Verify AnnualCopperQuota
        Assert.NotNull(loaded.CurrentQuota);
        Assert.Equal(1665, loaded.CurrentQuota.Year);
        Assert.Equal(500000, loaded.CurrentQuota.RequiredCopperMg);
        Assert.Equal(120000, loaded.CurrentQuota.DeliveredCopperMg);
        Assert.False(loaded.CurrentQuota.IsSettled);

        // Verify FourClassReputation
        Assert.Equal(250000, loaded.Reputation.TotalTradeVolumeMg);
        Assert.Equal(1, loaded.Reputation.MemorialsSubmitted);
        Assert.Equal(1, loaded.Reputation.CrisesResolved);
        Assert.Equal(400, loaded.Reputation.ReputationPoints);
    }

    // ---------------------------------------------------------------------
    // 7. Save/load resting orders in orderbook roundtrip
    // ---------------------------------------------------------------------

    [Fact]
    public void SaveLoad_OrderBookEscrow_Roundtrip()
    {
        var (world, _, house1, house2) = BuildWorld();

        var node = GetNingboMarket(world);

        // Create a resting BUY order with escrowed CurrencyLot
        var silverLot = CreateSilverLot(world, 50000, 50);
        var escrowBuy = new StorageLocation(StorageKind.MarketCounter, "escrow_buy_roundtrip");
        world.Storage.RegisterLot(silverLot, escrowBuy);

        var buyOrder = CurrencyDeliveryOrder.Buy(
            world.Ids.Next(),
            house1.HouseId,
            RawSilk,
            escrowBuy,
            world.Clock.Tick,
            silverLot,
            50,
            new NominalAmount(QingWenyin, 2));

        // Create a resting SELL order with escrowed GoodStack
        var silkStack = CreateSilkStack(world, 30);
        var escrowSell = new StorageLocation(StorageKind.MarketCounter, "escrow_sell_roundtrip");
        world.Storage.RegisterStack(silkStack, escrowSell);

        var sellOrder = CurrencyDeliveryOrder.Sell(
            world.Ids.Next(),
            house2.HouseId,
            RawSilk,
            escrowSell,
            world.Clock.Tick,
            silkStack,
            30,
            new NominalAmount(QingWenyin, 3));

        var book = node.BookFor(RawSilk);
        book.AddOrder(buyOrder);
        book.AddOrder(sellOrder);

        // Also add a barter order
        var copperStack = new GoodStack(world.Ids.Next(), CopperIngot, 100);
        world.Stacks[copperStack.StackId] = copperStack;
        var escrowBarter = new StorageLocation(StorageKind.MarketCounter, "escrow_barter_roundtrip");
        world.Storage.RegisterStack(copperStack, escrowBarter);

        var numeraire = new CurrencyId("genroku_chogin");
        var barterOrder = BarterOrder.Create(
            world.Ids.Next(),
            house1.HouseId,
            OrderSide.Buy,
            RawSilk,
            escrowBarter,
            world.Clock.Tick,
            copperStack,
            CopperIngot,
            50,
            numeraire,
            5);

        book.AddOrder(barterOrder);

        // Serialize and deserialize
        string json = WorldStateSerializer.Serialize(world);
        var cal = LunarCalendar.Load();
        var monsoon = MonsoonGraph.Load();
        var loaded = WorldStateSerializer.Deserialize(json, cal, monsoon);

        // Verify loaded market node has the orders
        var loadedNode = loaded.MarketFor("ningbo_zhapu");
        var loadedBook = loadedNode.BookFor(RawSilk);
        var loadedOrders = loadedBook.GetOrders().ToList();

        Assert.Equal(3, loadedOrders.Count);

        // Verify buy order
        var loadedBuy = loadedOrders.OfType<CurrencyDeliveryOrder>().First(o => o.Side == OrderSide.Buy);
        Assert.Equal(buyOrder.OrderId, loadedBuy.OrderId);
        Assert.Equal(OrderSide.Buy, loadedBuy.Side);
        Assert.Equal(50, loadedBuy.Quantity);
        Assert.Equal(2, loadedBuy.PricePerUnit.Count);
        Assert.Equal(QingWenyin, loadedBuy.PricePerUnit.Currency);
        Assert.Equal(silverLot.LotId, loadedBuy.EscrowedLot!.LotId);

        // Verify sell order
        var loadedSell = loadedOrders.OfType<CurrencyDeliveryOrder>().First(o => o.Side == OrderSide.Sell);
        Assert.Equal(sellOrder.OrderId, loadedSell.OrderId);
        Assert.Equal(OrderSide.Sell, loadedSell.Side);
        Assert.Equal(30, loadedSell.Quantity);
        Assert.Equal(3, loadedSell.PricePerUnit.Count);
        Assert.Equal(silkStack.StackId, loadedSell.EscrowedStack!.StackId);

        // Verify barter order
        var loadedBarter = loadedOrders.OfType<BarterOrder>().First();
        Assert.Equal(barterOrder.OrderId, loadedBarter.OrderId);
        Assert.Equal(OrderSide.Buy, loadedBarter.Side);
        Assert.Equal(CopperIngot, loadedBarter.EscrowedStack.Good);
        Assert.Equal(100, loadedBarter.EscrowedStack.Quantity);
        Assert.Equal(CopperIngot, loadedBarter.WantsGood);
        Assert.Equal(50, loadedBarter.WantsQuantity);
        Assert.Equal(numeraire, loadedBarter.Numeraire);
        Assert.Equal(5, loadedBarter.NumerairePerUnit);
    }

    // ---------------------------------------------------------------------
    // 8. Save/load PolicyState roundtrip
    // ---------------------------------------------------------------------

    [Fact]
    public void SaveLoad_PolicyState_Roundtrip()
    {
        var (world, _, _, _) = BuildWorld();

        // Mutate PolicyState knobs
        world.PolicyState.AnnualShinpaiQuota = 85;
        world.PolicyState.NagasakiCopperExportCapMg = 1000000;
        world.PolicyState.RequireSeafoodBarterForCopper = true;
        world.PolicyState.CopperFirstOfficialRatioPct = 75;
        world.PolicyState.CopperFirstDueDelayDays = 180;
        world.PolicyState.JiangnanTradeFrictionBps = 1000;
        world.PolicyState.SilkExportTaxBps = 500;
        world.PolicyState.QingStandardCashWeightMg = 15000;
        world.PolicyState.PrivateMeltWedgeBpsOverride = 200;
        world.PolicyState.PrivateMintWedgeBpsOverride = 300;
        world.PolicyState.GenrokuChoginSilverPurityBpsOverride = 9500;
        world.PolicyState.HoeiSilverPurityBpsOverride = 9600;
        world.PolicyState.HoeiCopperPurityBpsOverride = 9700;
        world.PolicyState.QianlongTinBpsOverride = 100;
        world.PolicyState.QianlongPrivateMeltWedgeBpsOverride = 150;

        // Add applied event IDs
        world.PolicyState.AppliedEventIds.Add("event_1695_genroku");
        world.PolicyState.AppliedEventIds.Add("event_1715_shotoku");

        // Serialize and deserialize
        string json = WorldStateSerializer.Serialize(world);
        var cal = LunarCalendar.Load();
        var monsoon = MonsoonGraph.Load();
        var loaded = WorldStateSerializer.Deserialize(json, cal, monsoon);

        var loadedState = loaded.PolicyState;

        // Verify all knobs
        Assert.Equal(85, loadedState.AnnualShinpaiQuota);
        Assert.Equal(1000000, loadedState.NagasakiCopperExportCapMg);
        Assert.True(loadedState.RequireSeafoodBarterForCopper);
        Assert.Equal(75, loadedState.CopperFirstOfficialRatioPct);
        Assert.Equal(180, loadedState.CopperFirstDueDelayDays);
        Assert.Equal(1000, loadedState.JiangnanTradeFrictionBps);
        Assert.Equal(500, loadedState.SilkExportTaxBps);
        Assert.Equal(15000, loadedState.QingStandardCashWeightMg);
        Assert.Equal(200, loadedState.PrivateMeltWedgeBpsOverride);
        Assert.Equal(300, loadedState.PrivateMintWedgeBpsOverride);
        Assert.Equal(9500, loadedState.GenrokuChoginSilverPurityBpsOverride);
        Assert.Equal(9600, loadedState.HoeiSilverPurityBpsOverride);
        Assert.Equal(9700, loadedState.HoeiCopperPurityBpsOverride);
        Assert.Equal(100, loadedState.QianlongTinBpsOverride);
        Assert.Equal(150, loadedState.QianlongPrivateMeltWedgeBpsOverride);

        // Verify AppliedEventIds
        Assert.Contains("event_1695_genroku", loadedState.AppliedEventIds);
        Assert.Contains("event_1715_shotoku", loadedState.AppliedEventIds);
        Assert.Equal(2, loadedState.AppliedEventIds.Count);
    }

    // ---------------------------------------------------------------------
    // 9. Save/load WealthIdeologyScale roundtrip
    // ---------------------------------------------------------------------

    [Fact]
    public void SaveLoad_WealthIdeologyScale_Roundtrip()
    {
        var (world, _, _, _) = BuildWorld();

        // Mutate WealthIdeologyScale
        var ideology = world.WealthIdeology;
        ideology.ApplyMemorialEffect(-150); // Value = -150
        ideology.Update(2200, 50); // RicePriceMgPerShi = 2200, SilverScarcityIndex = 50

        // Serialize and deserialize
        string json = WorldStateSerializer.Serialize(world);
        var cal = LunarCalendar.Load();
        var monsoon = MonsoonGraph.Load();
        var loaded = WorldStateSerializer.Deserialize(json, cal, monsoon);

        var loadedIdeology = loaded.WealthIdeology;

        Assert.Equal(ideology.Value, loadedIdeology.Value);
        Assert.Equal(2200, loadedIdeology.RicePriceMgPerShi);
        Assert.Equal(50, loadedIdeology.SilverScarcityIndex);
        Assert.Equal("偏商", loadedIdeology.GetLabel());
    }

    // ---------------------------------------------------------------------
    // 10. Save/load ship capacity & calendar date roundtrip
    // ---------------------------------------------------------------------

    [Fact]
    public void SaveLoad_ShipCapacityAndCalendar_Roundtrip()
    {
        var (world, _, house1, _) = BuildWorld(1665);

        // Create a ship with custom capacity
        var ship = new Ship(
            world.Ids.Next(),
            "TestShip",
            house1.HouseId,
            new StorageLocation(StorageKind.ShipHold, "hold_test"),
            "ningbo_zhapu",
            gridSlots: 35,
            maxCargoMassMg: 800000000);
        world.Ships[ship.ShipId] = ship;

        // Advance clock by 100 days
        for (int i = 0; i < 100; i++)
        {
            world.Clock.AdvanceOneDay();
        }

        long originalTick = world.Clock.Tick;
        int originalYear = world.Clock.CurrentDate.Year;
        int originalMonth = world.Clock.CurrentDate.Month;
        int originalDay = world.Clock.CurrentDate.Day;
        bool originalIsLeap = world.Clock.CurrentDate.IsLeap;

        // Serialize and deserialize
        string json = WorldStateSerializer.Serialize(world);
        var cal = LunarCalendar.Load();
        var monsoon = MonsoonGraph.Load();
        var loaded = WorldStateSerializer.Deserialize(json, cal, monsoon);

        // Verify ship capacity
        var loadedShip = loaded.Ships[ship.ShipId];
        Assert.Equal(35, loadedShip.GridSlots);
        Assert.Equal(800000000, loadedShip.MaxCargoMassMg);
        Assert.Equal("TestShip", loadedShip.Name);
        Assert.Equal(house1.HouseId, loadedShip.OwnerHouseId);
        Assert.Equal("ningbo_zhapu", loadedShip.CurrentPortId);

        // Verify calendar state matches exactly
        Assert.Equal(originalTick, loaded.Clock.Tick);
        Assert.Equal(originalYear, loaded.Clock.CurrentDate.Year);
        Assert.Equal(originalMonth, loaded.Clock.CurrentDate.Month);
        Assert.Equal(originalDay, loaded.Clock.CurrentDate.Day);
        Assert.Equal(originalIsLeap, loaded.Clock.CurrentDate.IsLeap);
    }
}