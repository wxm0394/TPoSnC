using System.Linq;
using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Markets;
using SilverCopper.CoreSim.Navigation;
using SilverCopper.CoreSim.Recipes;
using SilverCopper.CoreSim.Simulation;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Markets;

public class OrderBookTests
{
    private static readonly CurrencyId QingWenyin = new("qing_wenyin");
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

    [Fact]
    public void CurrencyDelivery_BuyAndSell_CrossAndTrade()
    {
        var (world, _, house1, house2) = BuildWorld();

        // House1 puts a silver lot in escrow (buy order)
        var silverLot = new CurrencyLot(
            world.Ids.Next(),
            QingWenyin,
            new MassMg(37300), // 1 qing_liang
            new PurityBps(9350),
            new PurityBps(650),
            new NominalAmount(QingWenyin, 1));
        world.Lots[silverLot.LotId] = silverLot;
        var escrowBuy = new StorageLocation(StorageKind.MarketCounter, "escrow_buy_1");
        world.Storage.RegisterLot(silverLot, escrowBuy);

        // House2 puts raw silk in escrow (sell order)
        var silkStack = new GoodStack(world.Ids.Next(), RawSilk, 100);
        world.Stacks[silkStack.StackId] = silkStack;
        var escrowSell = new StorageLocation(StorageKind.MarketCounter, "escrow_sell_1");
        world.Storage.RegisterStack(silkStack, escrowSell);

        // Create orders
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
            100,
            new NominalAmount(QingWenyin, 1));

        // Add to order book
        var node = world.MarketFor("ningbo_zhapu");
        var book = node.BookFor(RawSilk);
        book.AddOrder(buyOrder);
        book.AddOrder(sellOrder);

        // Clear
        var trades = book.Clear(world.Storage, world.Lots, world.Stacks, world.Ids);

        // Verify trade executed
        Assert.Single(trades);
        var trade = trades[0];
        Assert.Equal(TradeKind.CurrencyDelivery, trade.Kind);
        Assert.Equal(100, trade.Quantity);
        Assert.Equal(buyOrder.OrderId, trade.BuyOrderId);
        Assert.Equal(sellOrder.OrderId, trade.SellOrderId);

        // Verify lot moved to seller's warehouse
        var sellerWarehouse = new StorageLocation(StorageKind.Warehouse, $"wh_{house2.HouseId}");
        Assert.Equal(sellerWarehouse, world.Storage.GetLotLocation(silverLot.LotId));

        // Verify stack moved to buyer's warehouse
        var buyerWarehouse = new StorageLocation(StorageKind.Warehouse, $"wh_{house1.HouseId}");
        Assert.Equal(buyerWarehouse, world.Storage.GetStackLocation(silkStack.StackId));

        // Verify orders marked filled
        Assert.True(buyOrder.IsFilled);
        Assert.True(sellOrder.IsFilled);
    }

    [Fact]
    public void CurrencyDelivery_PartialFill_LeavesRemainingQuantity()
    {
        var (world, _, house1, house2) = BuildWorld();

        // House1 puts a silver lot in escrow (buy order for 100)
        var silverLot = new CurrencyLot(
            world.Ids.Next(),
            QingWenyin,
            new MassMg(37300),
            new PurityBps(9350),
            new PurityBps(650),
            new NominalAmount(QingWenyin, 1));
        world.Lots[silverLot.LotId] = silverLot;
        var escrowBuy = new StorageLocation(StorageKind.MarketCounter, "escrow_buy_2");
        world.Storage.RegisterLot(silverLot, escrowBuy);

        // House2 puts 50 raw silk in escrow (sell order for 50)
        var silkStack = new GoodStack(world.Ids.Next(), RawSilk, 50);
        world.Stacks[silkStack.StackId] = silkStack;
        var escrowSell = new StorageLocation(StorageKind.MarketCounter, "escrow_sell_2");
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
            50,
            new NominalAmount(QingWenyin, 1));

        var node = world.MarketFor("ningbo_zhapu");
        var book = node.BookFor(RawSilk);
        book.AddOrder(buyOrder);
        book.AddOrder(sellOrder);

        var trades = book.Clear(world.Storage, world.Lots, world.Stacks, world.Ids);

        Assert.Single(trades);
        Assert.Equal(50, trades[0].Quantity);

        // Sell order filled, buy order partially filled
        Assert.True(sellOrder.IsFilled);
        Assert.False(buyOrder.IsFilled);
        Assert.Equal(50, buyOrder.Quantity); // 50 remaining
    }

    [Fact]
    public void CurrencyDelivery_PriceNoCross_NoTrade()
    {
        var (world, _, house1, house2) = BuildWorld();

        var silverLot = new CurrencyLot(
            world.Ids.Next(),
            QingWenyin,
            new MassMg(37300),
            new PurityBps(9350),
            new PurityBps(650),
            new NominalAmount(QingWenyin, 1));
        world.Lots[silverLot.LotId] = silverLot;
        var escrowBuy = new StorageLocation(StorageKind.MarketCounter, "escrow_buy_3");
        world.Storage.RegisterLot(silverLot, escrowBuy);

        var silkStack = new GoodStack(world.Ids.Next(), RawSilk, 100);
        world.Stacks[silkStack.StackId] = silkStack;
        var escrowSell = new StorageLocation(StorageKind.MarketCounter, "escrow_sell_3");
        world.Storage.RegisterStack(silkStack, escrowSell);

        // Buy at 1, sell at 2 - no cross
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
            100,
            new NominalAmount(QingWenyin, 2));

        var node = world.MarketFor("ningbo_zhapu");
        node.BookFor(RawSilk).AddOrder(buyOrder);
        node.BookFor(RawSilk).AddOrder(sellOrder);

        var trades = node.Clear(world.Storage, world.Lots, world.Stacks, world.Ids);

        Assert.Empty(trades);
        Assert.False(buyOrder.IsFilled);
        Assert.False(sellOrder.IsFilled);
    }

    [Fact]
    public void Barter_MatchingGoodsAndPrices_TradeExecuted()
    {
        var (world, _, house1, house2) = BuildWorld();

        // House1 has raw silk, wants copper ingot
        var silkStack = new GoodStack(world.Ids.Next(), RawSilk, 100);
        world.Stacks[silkStack.StackId] = silkStack;
        var escrow1 = new StorageLocation(StorageKind.MarketCounter, "escrow_barter_1");
        world.Storage.RegisterStack(silkStack, escrow1);

        // House2 has copper ingot, wants raw silk
        var copperStack = new GoodStack(world.Ids.Next(), CopperIngot, 200);
        world.Stacks[copperStack.StackId] = copperStack;
        var escrow2 = new StorageLocation(StorageKind.MarketCounter, "escrow_barter_2");
        world.Storage.RegisterStack(copperStack, escrow2);

        // Use Japanese 丁银 as numeraire
        var numeraire = new CurrencyId("genroku_chogin");

        // House1 buy: offers 100 raw silk, wants 200 copper, at 2 numeraire per silk
        var buyOrder = BarterOrder.Create(
            world.Ids.Next(),
            house1.HouseId,
            OrderSide.Buy,
            RawSilk,
            escrow1,
            world.Clock.Tick,
            silkStack,
            CopperIngot,
            200,
            numeraire,
            2);

        // House2 sell: offers 200 copper, wants 100 silk, at 1 numeraire per copper
        var sellOrder = BarterOrder.Create(
            world.Ids.Next(),
            house2.HouseId,
            OrderSide.Sell,
            CopperIngot,
            escrow2,
            world.Clock.Tick,
            copperStack,
            RawSilk,
            100,
            numeraire,
            1);

        var node = world.MarketFor("ningbo_zhapu");
        // Buy order offers raw_silk -> raw_silk book; sell order offers copper -> copper book
        node.BookFor(RawSilk).AddOrder(buyOrder);
        node.BookFor(CopperIngot).AddOrder(sellOrder);

        var trades = node.Clear(world.Storage, world.Lots, world.Stacks, world.Ids);

        Assert.Single(trades);
        var trade = trades[0];
        Assert.Equal(TradeKind.Barter, trade.Kind);
        Assert.Equal(100, trade.Quantity);

        // The escrowed stacks keep the untraded remainder at the counter; the
        // traded quantity is delivered to the counterparty warehouse.
        Assert.Equal(0, silkStack.Quantity);
        Assert.Equal(100, copperStack.Quantity);
        Assert.Equal(escrow1, world.Storage.GetStackLocation(silkStack.StackId));
        Assert.Equal(escrow2, world.Storage.GetStackLocation(copperStack.StackId));

        // The delivered stacks (tradeQty = 100) arrive at the counterparty warehouses.
        var house1Wh = new StorageLocation(StorageKind.Warehouse, $"wh_{house1.HouseId}");
        var house2Wh = new StorageLocation(StorageKind.Warehouse, $"wh_{house2.HouseId}");
        var deliveredSilk = world.Stacks.Values.Single(s => s.Good == RawSilk && s.Quantity == 100 && world.Storage.GetStackLocation(s.StackId) == house2Wh);
        var deliveredCopper = world.Stacks.Values.Single(s => s.Good == CopperIngot && s.Quantity == 100 && world.Storage.GetStackLocation(s.StackId) == house1Wh);
        Assert.Equal(100, deliveredSilk.Quantity);
        Assert.Equal(100, deliveredCopper.Quantity);

        Assert.True(buyOrder.IsFilled);
        Assert.True(sellOrder.IsFilled);
    }

    [Fact]
    public void Barter_PriceNoCross_NoTrade()
    {
        var (world, _, house1, house2) = BuildWorld();

        var silkStack = new GoodStack(world.Ids.Next(), RawSilk, 100);
        world.Stacks[silkStack.StackId] = silkStack;
        var escrow1 = new StorageLocation(StorageKind.MarketCounter, "escrow_barter_3");
        world.Storage.RegisterStack(silkStack, escrow1);

        var copperStack = new GoodStack(world.Ids.Next(), CopperIngot, 200);
        world.Stacks[copperStack.StackId] = copperStack;
        var escrow2 = new StorageLocation(StorageKind.MarketCounter, "escrow_barter_4");
        world.Storage.RegisterStack(copperStack, escrow2);

        var numeraire = new CurrencyId("genroku_chogin");

        // Buy at 1 numeraire per silk, sell at 2 numeraire per copper - no cross
        var buyOrder = BarterOrder.Create(
            world.Ids.Next(),
            house1.HouseId,
            OrderSide.Buy,
            RawSilk,
            escrow1,
            world.Clock.Tick,
            silkStack,
            CopperIngot,
            200,
            numeraire,
            1);

        var sellOrder = BarterOrder.Create(
            world.Ids.Next(),
            house2.HouseId,
            OrderSide.Sell,
            CopperIngot,
            escrow2,
            world.Clock.Tick,
            copperStack,
            RawSilk,
            100,
            numeraire,
            2);

        var node = world.MarketFor("ningbo_zhapu");
        node.BookFor(RawSilk).AddOrder(buyOrder);
        node.BookFor(CopperIngot).AddOrder(sellOrder);

        var trades = node.Clear(world.Storage, world.Lots, world.Stacks, world.Ids);

        Assert.Empty(trades);
        Assert.False(buyOrder.IsFilled);
        Assert.False(sellOrder.IsFilled);
    }

    [Fact]
    public void CancelOrder_RemovesFromBook()
    {
        var (world, _, house1, house2) = BuildWorld();

        var silverLot = new CurrencyLot(
            world.Ids.Next(),
            QingWenyin,
            new MassMg(37300),
            new PurityBps(9350),
            new PurityBps(650),
            new NominalAmount(QingWenyin, 1));
        world.Lots[silverLot.LotId] = silverLot;
        var escrowBuy = new StorageLocation(StorageKind.MarketCounter, "escrow_cancel_1");
        world.Storage.RegisterLot(silverLot, escrowBuy);

        var buyOrder = CurrencyDeliveryOrder.Buy(
            world.Ids.Next(),
            house1.HouseId,
            RawSilk,
            escrowBuy,
            world.Clock.Tick,
            silverLot,
            100,
            new NominalAmount(QingWenyin, 1));

        var node = world.MarketFor("ningbo_zhapu");
        var book = node.BookFor(RawSilk);
        book.AddOrder(buyOrder);

        // Cancel
        Assert.True(book.RemoveOrder(buyOrder.OrderId));
        Assert.Empty(book.GetOrders());
    }

    [Fact]
    public void MultipleOrders_SortedByPrice_BestPriceFillsFirst()
    {
        var (world, _, house1, house2, house3) = BuildWorldWithThreeHouses();

        // House1: buy at 3 (highest bid)
        var lot1 = new CurrencyLot(world.Ids.Next(), QingWenyin, new MassMg(37300), new PurityBps(9350), new PurityBps(650), new NominalAmount(QingWenyin, 1));
        world.Lots[lot1.LotId] = lot1;
        var escrow1 = new StorageLocation(StorageKind.MarketCounter, "escrow_multi_1");
        world.Storage.RegisterLot(lot1, escrow1);
        var buy1 = CurrencyDeliveryOrder.Buy(world.Ids.Next(), house1.HouseId, RawSilk, escrow1, world.Clock.Tick, lot1, 50, new NominalAmount(QingWenyin, 3));

        // House2: buy at 2
        var lot2 = new CurrencyLot(world.Ids.Next(), QingWenyin, new MassMg(37300), new PurityBps(9350), new PurityBps(650), new NominalAmount(QingWenyin, 1));
        world.Lots[lot2.LotId] = lot2;
        var escrow2 = new StorageLocation(StorageKind.MarketCounter, "escrow_multi_2");
        world.Storage.RegisterLot(lot2, escrow2);
        var buy2 = CurrencyDeliveryOrder.Buy(world.Ids.Next(), house2.HouseId, RawSilk, escrow2, world.Clock.Tick, lot2, 50, new NominalAmount(QingWenyin, 2));

        // House3: sell at 1 (lowest ask)
        var silk = new GoodStack(world.Ids.Next(), RawSilk, 100);
        world.Stacks[silk.StackId] = silk;
        var escrow3 = new StorageLocation(StorageKind.MarketCounter, "escrow_multi_3");
        world.Storage.RegisterStack(silk, escrow3);
        var sell = CurrencyDeliveryOrder.Sell(world.Ids.Next(), house3.HouseId, RawSilk, escrow3, world.Clock.Tick, silk, 100, new NominalAmount(QingWenyin, 1));

        var node = world.MarketFor("ningbo_zhapu");
        var book = node.BookFor(RawSilk);
        book.AddOrder(buy1);
        book.AddOrder(buy2);
        book.AddOrder(sell);

        var trades = book.Clear(world.Storage, world.Lots, world.Stacks, world.Ids);

        // Should get 2 trades: sell 50 to buy1 (price 3), sell 50 to buy2 (price 2)
        Assert.Equal(2, trades.Count);
        Assert.Equal(buy1.OrderId, trades[0].BuyOrderId); // Highest bid fills first
        Assert.Equal(buy2.OrderId, trades[1].BuyOrderId);
        Assert.True(buy1.IsFilled);
        Assert.True(buy2.IsFilled);
        Assert.True(sell.IsFilled);
    }

    private static (WorldState World, DayTickEngine Engine, TradingHouse House1, TradingHouse House2, TradingHouse House3) BuildWorldWithThreeHouses()
    {
        var cal = LunarCalendar.Load();
        var clock = new LunarClock(cal, 1645);
        var monsoon = MonsoonGraph.Load();
        var upkeep = UpkeepCatalog.Load();
        var ports = PortCatalog.Load();

        var world = new WorldState(clock, monsoon);

        var house1 = new TradingHouse(world.Ids.Next(), "House1", new StorageLocation(StorageKind.Warehouse, "wh_house1"));
        world.Houses[house1.HouseId] = house1;

        var house2 = new TradingHouse(world.Ids.Next(), "House2", new StorageLocation(StorageKind.Warehouse, "wh_house2"));
        world.Houses[house2.HouseId] = house2;

        var house3 = new TradingHouse(world.Ids.Next(), "House3", new StorageLocation(StorageKind.Warehouse, "wh_house3"));
        world.Houses[house3.HouseId] = house3;

        var engine = new DayTickEngine(world, upkeep, ports);
        return (world, engine, house1, house2, house3);
    }
}
