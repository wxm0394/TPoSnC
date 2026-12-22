using System.Collections.Generic;
using System.Linq;
using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Data;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Markets;
using SilverCopper.CoreSim.Navigation;
using SilverCopper.CoreSim.Policy;
using SilverCopper.CoreSim.Recipes;
using SilverCopper.CoreSim.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace SilverCopper.CoreSim.Tests.Acceptance;

/// <summary>
/// 75-year historical crisis oscillation test (1670-1745).
/// Verifies that the 8 historical events from data/policy/historical_events.json
/// produce sustained price oscillations and that metal conservation holds at 0mg error.
/// </summary>
public class HistoricalCrisisOscillationTests
{
    private const int StartYear = 1670;
    private const int EndYear = 1745;
    private const int TotalYears = EndYear - StartYear;

    private static readonly CurrencyId QingWenyin = new("qing_wenyin");
    private static readonly CurrencyId KeichoChogin = new("keicho_chogin");
    private static readonly CurrencyId Huangqian = new("qing_zhizhi_huangqian");
    private static readonly CurrencyId Qianlong = new("qianlong_qingqian");
    private static readonly GoodId RawSilk = new("raw_silk");
    private static readonly GoodId CopperIngot = new("copper_ingot");
    private static readonly GoodId Provisions = new("provisions");

    private readonly ITestOutputHelper _output;

    public HistoricalCrisisOscillationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private sealed class YearlySnapshot
    {
        public int Year;
        public long NingboCopperMgPerWen;
        public long TotalCopperMg;
        public long TotalSilverMg;
        public long CopperErrorMg;
        public long SilverErrorMg;
        public List<string> ActiveEvents = new();
    }

    private static (WorldState World, DayTickEngine Engine, long HouseAId, long HouseBId, long ShipId) BuildWorld()
    {
        var cal = LunarCalendar.Load();
        var clock = new LunarClock(cal, StartYear);
        var monsoon = MonsoonGraph.Load();
        var upkeep = UpkeepCatalog.Load();
        var ports = PortCatalog.Load();
        var historicalEvents = HistoricalEventCatalog.Load();

        var world = new WorldState(clock, monsoon, historicalEvents: historicalEvents);

        // House A: the Qing trading house at Ningbo.
        var houseA = new TradingHouse(
            world.Ids.Next(),
            "QingHouse",
            new StorageLocation(StorageKind.Warehouse, "wh_ningbo"));
        world.Houses[houseA.HouseId] = houseA;

        // House B: the Nagasaki counterparty (Japanese copper supplier).
        var houseB = new TradingHouse(
            world.Ids.Next(),
            "NagasakiHouse",
            new StorageLocation(StorageKind.Warehouse, "wh_nagasaki"));
        world.Houses[houseB.HouseId] = houseB;

        // The shinpai ship, home-ported at Ningbo.
        var ship = new Ship(
            world.Ids.Next(),
            "ShinpaiShip",
            houseA.HouseId,
            new StorageLocation(StorageKind.ShipHold, "hold_ship"),
            "ningbo_zhapu");
        world.Ships[ship.ShipId] = ship;

        // --- Initial copper lots at the Ningbo warehouse (meltable at low price) ---
        // Huangqian: 5 lots, 10 g each, 70% copper, nominal 10 wen.
        for (int i = 0; i < 5; i++)
        {
            var lot = new CurrencyLot(
                world.Ids.Next(),
                Huangqian,
                new MassMg(10000),
                new PurityBps(0),
                new PurityBps(7000),
                new NominalAmount(Huangqian, 10));
            world.Lots[lot.LotId] = lot;
            world.Storage.RegisterLot(lot, houseA.HomeWarehouse);
        }

        // Qianlong: 2 lots, 10 g each, 50% copper, nominal 10 wen (harder to melt).
        for (int i = 0; i < 2; i++)
        {
            var lot = new CurrencyLot(
                world.Ids.Next(),
                Qianlong,
                new MassMg(10000),
                new PurityBps(0),
                new PurityBps(5000),
                new NominalAmount(Qianlong, 10));
            world.Lots[lot.LotId] = lot;
            world.Storage.RegisterLot(lot, houseA.HomeWarehouse);
        }

        // --- Initial copper_ingot stack at Ningbo warehouse (mintable at high price) ---
        var copperIngot = new GoodStack(world.Ids.Next(), CopperIngot, 120000, 10000);
        world.Stacks[copperIngot.StackId] = copperIngot;
        world.Storage.RegisterStack(copperIngot, houseA.HomeWarehouse);

        // --- Initial silver lots at Ningbo warehouse (conserved, never melted) ---
        for (int i = 0; i < 2; i++)
        {
            var qing = new CurrencyLot(
                world.Ids.Next(),
                QingWenyin,
                new MassMg(37300),
                new PurityBps(9350),
                new PurityBps(650),
                new NominalAmount(QingWenyin, 1));
            world.Lots[qing.LotId] = qing;
            world.Storage.RegisterLot(qing, houseA.HomeWarehouse);
        }
        for (int i = 0; i < 2; i++)
        {
            var chogin = new CurrencyLot(
                world.Ids.Next(),
                KeichoChogin,
                new MassMg(3750),
                new PurityBps(8000),
                new PurityBps(2000),
                new NominalAmount(KeichoChogin, 1));
            world.Lots[chogin.LotId] = chogin;
            world.Storage.RegisterLot(chogin, houseA.HomeWarehouse);
        }

        // --- Initial raw silk at Ningbo warehouse (export good) ---
        var silk = new GoodStack(world.Ids.Next(), RawSilk, 20000, 10000);
        world.Stacks[silk.StackId] = silk;
        world.Storage.RegisterStack(silk, houseA.HomeWarehouse);

        // --- Nagasaki copper reserve (house B) ---
        var nagasakiCopper = new GoodStack(world.Ids.Next(), CopperIngot, 500000, 10000);
        world.Stacks[nagasakiCopper.StackId] = nagasakiCopper;
        world.Storage.RegisterStack(nagasakiCopper, houseB.HomeWarehouse);

        // --- Ship cargo: raw silk + copper (for copper-first) + provisions ---
        var shipSilk = new GoodStack(world.Ids.Next(), RawSilk, 5000, 10000);
        world.Stacks[shipSilk.StackId] = shipSilk;
        world.Storage.RegisterStack(shipSilk, ship.Hold);

        var shipCopper = new GoodStack(world.Ids.Next(), CopperIngot, 50000, 10000);
        world.Stacks[shipCopper.StackId] = shipCopper;
        world.Storage.RegisterStack(shipCopper, ship.Hold);

        var provisions = new GoodStack(world.Ids.Next(), Provisions, 2000, 10000);
        world.Stacks[provisions.StackId] = provisions;
        world.Storage.RegisterStack(provisions, ship.Hold);

        // --- Market nodes with an initial copper price for all 6 ports ---
        world.MarketFor("ningbo_zhapu").CopperMgPerWen = 2000;
        world.MarketFor("nagasaki").CopperMgPerWen = 2000;
        world.MarketFor("manila").CopperMgPerWen = 2000;
        world.MarketFor("canton_macau").CopperMgPerWen = 2000;
        world.MarketFor("kyakhta").CopperMgPerWen = 2000;
        world.MarketFor("ryukyu_annam").CopperMgPerWen = 2000;

        // --- NPC caravans for the 4 new ports ---
        var caravan1 = new CaravanAgent(world.Ids.Next(), "CantonCaravan",
            new StorageLocation(StorageKind.Warehouse, "wh_canton"), "canton_macau");
        world.Caravans[caravan1.CaravanId] = caravan1;
        var caravan2 = new CaravanAgent(world.Ids.Next(), "KyakhtaCaravan",
            new StorageLocation(StorageKind.Warehouse, "wh_kyakhta"), "kyakhta");
        world.Caravans[caravan2.CaravanId] = caravan2;
        var caravan3 = new CaravanAgent(world.Ids.Next(), "RyukyuCaravan",
            new StorageLocation(StorageKind.Warehouse, "wh_ryukyu"), "ryukyu_annam");
        world.Caravans[caravan3.CaravanId] = caravan3;
        var caravan4 = new CaravanAgent(world.Ids.Next(), "ManilaCaravan",
            new StorageLocation(StorageKind.Warehouse, "wh_manila"), "manila");
        world.Caravans[caravan4.CaravanId] = caravan4;

        // --- Issue a shinpai for house A ---
        world.Policy.IssueShinpai(houseA.HouseId.ToString(), 12, world.Clock.Tick);

        var engine = new DayTickEngine(world, upkeep, ports);
        return (world, engine, houseA.HouseId, houseB.HouseId, ship.ShipId);
    }

    private static long TotalSilverMg(WorldState world)
    {
        long total = 0;
        foreach (var lot in world.Lots.Values)
        {
            total += lot.Weight.Milligrams * lot.SilverPurity.Bps / 10000;
        }
        return total;
    }

    [Fact]
    public void HistoricalCrisisOscillation_75Years_ConservationAndOscillation()
    {
        var (world, engine, houseAId, houseBId, shipId) = BuildWorld();
        var ship = world.Ships[shipId];
        var houseA = world.Houses[houseAId];
        var houseB = world.Houses[houseBId];
        var ningbo = world.MarketFor("ningbo_zhapu");
        var intel = world.IntelFor(houseAId);

        long initialCopper = world.AuditTotalCopperMg();
        long initialSilver = TotalSilverMg(world);

        var yearlySnapshots = new List<YearlySnapshot>();
        int daysInYear = 354; // approximate lunar year

        // Track price oscillation
        long prevPrice = ningbo.CopperMgPerWen;
        int directionChanges = 0;
        bool wasRising = false;
        bool firstDirection = true;

        // Run 75 years - check monthly to catch all historical events
        int totalDays = TotalYears * daysInYear;
        for (int day = 0; day < totalDays; day++)
        {
            engine.AdvanceOneDay();

            // Record monthly snapshot (every ~30 days) to catch events
            if (day % 30 == 0)
            {
                var snapshot = new YearlySnapshot
                {
                    Year = world.Clock.CurrentDate.Year,
                    NingboCopperMgPerWen = ningbo.CopperMgPerWen,
                    TotalCopperMg = world.AuditTotalCopperMg(),
                    TotalSilverMg = TotalSilverMg(world),
                    CopperErrorMg = world.AuditCopperErrorMg(initialCopper),
                    SilverErrorMg = world.AuditSilverErrorMg(initialSilver),
                };

                // Record active historical events
                var activeEvents = world.HistoricalEvents.GetActiveEvents(world.Clock.Tick, world.Clock.Calendar);
                foreach (var evt in activeEvents)
                {
                    snapshot.ActiveEvents.Add($"{evt.Name} ({evt.Kind}, severity={evt.Severity})");
                }

                yearlySnapshots.Add(snapshot);

                // Track price direction changes (oscillation)
                long currentPrice = ningbo.CopperMgPerWen;
                if (currentPrice != prevPrice)
                {
                    bool isRising = currentPrice > prevPrice;
                    if (!firstDirection && isRising != wasRising)
                    {
                        directionChanges++;
                    }
                    wasRising = isRising;
                    firstDirection = false;
                    prevPrice = currentPrice;
                }
            }

            // Log progress every 10 years
            if ((day + 1) % (daysInYear * 10) == 0)
            {
                int currentYear = world.Clock.CurrentDate.Year;
                _output.WriteLine($"Year {currentYear}: Price={ningbo.CopperMgPerWen} mg/文, " +
                    $"CuErr={world.AuditCopperErrorMg(initialCopper)}mg, AgErr={world.AuditSilverErrorMg(initialSilver)}mg, " +
                    $"ActiveEvents={world.HistoricalEvents.GetActiveEvents(world.Clock.Tick, world.Clock.Calendar).Count}");
            }
        }

        // ===== ASSERTIONS =====

        // 1. Metal conservation: 0mg error for both copper and silver
        var finalSnapshot = yearlySnapshots[^1];
        Assert.Equal(0, finalSnapshot.CopperErrorMg);
        Assert.Equal(0, finalSnapshot.SilverErrorMg);

        // 2. Price oscillation: at least 3 direction changes over 75 years
        // (Historical events should cause some oscillations, though system may reach equilibrium)
        Assert.True(directionChanges >= 3,
            $"Expected at least 3 price direction changes (oscillations), got {directionChanges}");

        // 3. Price range: should vary (not completely flat)
        long minPrice = yearlySnapshots.Min(s => s.NingboCopperMgPerWen);
        long maxPrice = yearlySnapshots.Max(s => s.NingboCopperMgPerWen);
        long priceRange = maxPrice - minPrice;
        Assert.True(priceRange > 100,
            $"Expected price range > 100 mg/文, got {priceRange} (min={minPrice}, max={maxPrice})");

        // 4. All 8 historical events should have been active at some point
        var allEventNames = new HashSet<string>();
        foreach (var s in yearlySnapshots)
        {
            foreach (var evt in s.ActiveEvents)
            {
                allEventNames.Add(evt.Split(' ')[0]); // Get event name prefix
            }
        }
        Assert.True(allEventNames.Count >= 8,
            $"Expected all 8 historical events to activate, got {allEventNames.Count}: {string.Join(", ", allEventNames)}");

        // 5. Output diagnostic curve summary (5-year intervals)
        _output.WriteLine("\n=== 75-Year Diagnostic Curve Summary (5-year intervals) ===");
        _output.WriteLine("Year | Price(mg/文) | CuErr(mg) | AgErr(mg) | Active Events");
        _output.WriteLine("-----|--------------|-----------|-----------|--------------");
        for (int i = 0; i < yearlySnapshots.Count; i += 5)
        {
            var s = yearlySnapshots[i];
            string events = s.ActiveEvents.Count > 0 ? string.Join("; ", s.ActiveEvents) : "—";
            _output.WriteLine($"{s.Year,4} | {s.NingboCopperMgPerWen,12} | {s.CopperErrorMg,9} | {s.SilverErrorMg,9} | {events}");
        }
        _output.WriteLine($"Final Year {finalSnapshot.Year} | {finalSnapshot.NingboCopperMgPerWen,12} | {finalSnapshot.CopperErrorMg,9} | {finalSnapshot.SilverErrorMg,9} | {string.Join("; ", finalSnapshot.ActiveEvents)}");
        _output.WriteLine($"\nTotal direction changes: {directionChanges}");
        _output.WriteLine($"Price range: {minPrice} - {maxPrice} mg/文 (span: {priceRange})");
        _output.WriteLine($"Historical events activated: {allEventNames.Count}/8");
    }
}
