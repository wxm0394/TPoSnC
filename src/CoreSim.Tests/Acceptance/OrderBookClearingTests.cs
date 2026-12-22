using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Markets;
using SilverCopper.CoreSim.Navigation;
using SilverCopper.CoreSim.Recipes;
using SilverCopper.CoreSim.Simulation;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Acceptance;

/// <summary>
/// Acceptance tests for ARCHITECTURE.md §5 / §11 Step 5: the order book clears
/// currency delivery and barter in one round, with escrow lots and stacks.
/// </summary>
public class OrderBookClearingTests
{
    private static readonly CurrencyId QingWenyin = new("qing_wenyin");
    private static readonly CurrencyId GenrokuChogin = new("genroku_chogin");
    private static readonly GoodId RawSilk = new("raw_silk");
    private static readonly GoodId CopperIngot = new("copper_ingot");

    private static (WorldState World, DayTickEngine Engine, TradingHouse House1, TradingHouse House2) BuildWorld()
    {
        var cal = LunarCalendar.Load();
        var clock = new LunarClock(cal, 1645);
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

    private static CurrencyLot MakeSilverLot(WorldState world, long nominal)
    {
        var lot = new CurrencyLot(
            world.Ids.Next(),
            QingWenyin,
            new MassMg(37300),
            new PurityBps(9350),
            new PurityBps(650),
            new NominalAmount(QingWenyin, nominal));
        world.Lots[lot.LotId] = lot;
        return lot;
    }

    private static GoodStack MakeStack(WorldState world, GoodId good, long qty)
    {
        var stack = new GoodStack(world.Ids.Next(), good, qty);
        world.Stacks[stack.StackId] = stack;
        return stack;
    }

    [Fact]
    public void CurrencyDelivery_PlacedViaCommand_ClearsInOneDayTick()
    {
        var (world, engine, house1, house2) = BuildWorld();

        // House1 escrows silver to buy raw silk; House2 escrows silk to sell.
        var silverLot = MakeSilverLot(world, 1);
        var escrowBuy = new StorageLocation(StorageKind.MarketCounter, "escrow_buy_acc");
        world.Storage.RegisterLot(silverLot, escrowBuy);

        var silkStack = MakeStack(world, RawSilk, 100);
        var escrowSell = new StorageLocation(StorageKind.MarketCounter, "escrow_sell_acc");
        world.Storage.RegisterStack(silkStack, escrowSell);

        var buyOrder = CurrencyDeliveryOrder.Buy(
            world.Ids.Next(), house1.HouseId, RawSilk, escrowBuy, world.Clock.Tick,
            silverLot, 100, new NominalAmount(QingWenyin, 1));
        var sellOrder = CurrencyDeliveryOrder.Sell(
            world.Ids.Next(), house2.HouseId, RawSilk, escrowSell, world.Clock.Tick,
            silkStack, 100, new NominalAmount(QingWenyin, 1));

        // Place both orders via commands, then advance one day to clear.
        world.Commands.Enqueue(new PlaceOrderCommand("ningbo_zhapu", buyOrder));
        world.Commands.Enqueue(new PlaceOrderCommand("ningbo_zhapu", sellOrder));
        engine.AdvanceOneDay();

        // Both orders filled; lot moved to seller, stack to buyer.
        Assert.True(buyOrder.IsFilled);
        Assert.True(sellOrder.IsFilled);

        var sellerWarehouse = new StorageLocation(StorageKind.Warehouse, $"wh_{house2.HouseId}");
        var buyerWarehouse = new StorageLocation(StorageKind.Warehouse, $"wh_{house1.HouseId}");
        Assert.Equal(sellerWarehouse, world.Storage.GetLotLocation(silverLot.LotId));
        Assert.Equal(buyerWarehouse, world.Storage.GetStackLocation(silkStack.StackId));
    }

    [Fact]
    public void Barter_PlacedViaCommand_ClearsInOneDayTick_NumeraireNotTransferred()
    {
        var (world, engine, house1, house2) = BuildWorld();

        // House1 offers raw silk, wants copper. House2 offers copper, wants silk.
        var silkStack = MakeStack(world, RawSilk, 100);
        var escrow1 = new StorageLocation(StorageKind.MarketCounter, "escrow_barter_acc1");
        world.Storage.RegisterStack(silkStack, escrow1);

        var copperStack = MakeStack(world, CopperIngot, 200);
        var escrow2 = new StorageLocation(StorageKind.MarketCounter, "escrow_barter_acc2");
        world.Storage.RegisterStack(copperStack, escrow2);

        // Both quote 1 numeraire per unit, so they cross.
        var buyOrder = BarterOrder.Create(
            world.Ids.Next(), house1.HouseId, OrderSide.Buy, RawSilk, escrow1, world.Clock.Tick,
            silkStack, CopperIngot, 200, GenrokuChogin, 1);
        var sellOrder = BarterOrder.Create(
            world.Ids.Next(), house2.HouseId, OrderSide.Sell, CopperIngot, escrow2, world.Clock.Tick,
            copperStack, RawSilk, 100, GenrokuChogin, 1);

        world.Commands.Enqueue(new PlaceOrderCommand("ningbo_zhapu", buyOrder));
        world.Commands.Enqueue(new PlaceOrderCommand("ningbo_zhapu", sellOrder));
        engine.AdvanceOneDay();

        // Both filled. The escrowed stacks keep the untraded remainder at the
        // counter; the traded quantity (tradeQty = 100) is delivered to the
        // counterparty warehouse.
        Assert.True(buyOrder.IsFilled);
        Assert.True(sellOrder.IsFilled);

        Assert.Equal(0, silkStack.Quantity);
        Assert.Equal(100, copperStack.Quantity);
        Assert.Equal(escrow1, world.Storage.GetStackLocation(silkStack.StackId));
        Assert.Equal(escrow2, world.Storage.GetStackLocation(copperStack.StackId));

        var house1Wh = new StorageLocation(StorageKind.Warehouse, $"wh_{house1.HouseId}");
        var house2Wh = new StorageLocation(StorageKind.Warehouse, $"wh_{house2.HouseId}");
        Assert.Contains(world.Stacks.Values, s => s.Good == RawSilk && s.Quantity == 100 && world.Storage.GetStackLocation(s.StackId) == house2Wh);
        Assert.Contains(world.Stacks.Values, s => s.Good == CopperIngot && s.Quantity == 100 && world.Storage.GetStackLocation(s.StackId) == house1Wh);
    }

    [Fact]
    public void CancelOrder_PlacedViaCommand_RemovesOrderBeforeClearing()
    {
        var (world, engine, house1, house2) = BuildWorld();

        var silverLot = MakeSilverLot(world, 1);
        var escrowBuy = new StorageLocation(StorageKind.MarketCounter, "escrow_buy_cancel");
        world.Storage.RegisterLot(silverLot, escrowBuy);

        var silkStack = MakeStack(world, RawSilk, 100);
        var escrowSell = new StorageLocation(StorageKind.MarketCounter, "escrow_sell_cancel");
        world.Storage.RegisterStack(silkStack, escrowSell);

        var buyOrder = CurrencyDeliveryOrder.Buy(
            world.Ids.Next(), house1.HouseId, RawSilk, escrowBuy, world.Clock.Tick,
            silverLot, 100, new NominalAmount(QingWenyin, 1));
        var sellOrder = CurrencyDeliveryOrder.Sell(
            world.Ids.Next(), house2.HouseId, RawSilk, escrowSell, world.Clock.Tick,
            silkStack, 100, new NominalAmount(QingWenyin, 1));

        world.Commands.Enqueue(new PlaceOrderCommand("ningbo_zhapu", buyOrder));
        world.Commands.Enqueue(new PlaceOrderCommand("ningbo_zhapu", sellOrder));
        world.Commands.Enqueue(new CancelOrderCommand("ningbo_zhapu", buyOrder.OrderId));
        engine.AdvanceOneDay();

        // Buy order cancelled, so no trade; sell order remains unfilled.
        Assert.True(buyOrder.IsCancelled);
        Assert.False(buyOrder.IsFilled);
        Assert.False(sellOrder.IsFilled);
    }
}
