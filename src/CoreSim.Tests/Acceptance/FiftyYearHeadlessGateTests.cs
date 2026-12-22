using System.Linq;
using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Intel;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Markets;
using SilverCopper.CoreSim.Navigation;
using SilverCopper.CoreSim.Recipes;
using SilverCopper.CoreSim.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace SilverCopper.CoreSim.Tests.Acceptance;

/// <summary>
/// The fifty-lunar-year headless acceptance gate (ARCHITECTURE.md §10, §11 Step 7).
/// A fixed-seed minimal historical scenario (1665-1715, ~18,200+ day ticks) with
/// ningbo_zhapu + nagasaki, monsoon edges both directions, qing silver + Japanese
/// chogin, huangqian + qianlong coins, raw silk + copper, and one shinpai ship doing
/// round trips with barter and copper-first. A phase shock (years 15-25) tightens
/// Nagasaki copper supply. Five mandatory assertions:
///   1. Metal conservation: 0 mg error for both copper and silver.
///   2. Monsoon lock: every closed-month Sail command is rejected.
///   3. Information fog: intel is not refreshed before the ship arrives.
///   4. Determinism: same seed twice gives identical ComputeStateHash(); a
///      save-at-year-25 -> load -> continue run matches the one-shot 50-year hash.
///   5. A console diagnostic table every 5 lunar years via ITestOutputHelper.
/// </summary>
public class FiftyYearHeadlessGateTests
{
    private const int StartYear = 1665;
    private const int EndYear = 1715;
    private const int ShockStart = StartYear + 15; // 1680
    private const int ShockEnd = StartYear + 25;   // 1690

    private static readonly CurrencyId QingWenyin = new("qing_wenyin");
    private static readonly CurrencyId KeichoChogin = new("keicho_chogin");
    private static readonly CurrencyId Huangqian = new("qing_zhizhi_huangqian");
    private static readonly CurrencyId Qianlong = new("qianlong_qingqian");
    private static readonly GoodId RawSilk = new("raw_silk");
    private static readonly GoodId CopperIngot = new("copper_ingot");
    private static readonly GoodId Provisions = new("provisions");

    private readonly ITestOutputHelper _output;

    public FiftyYearHeadlessGateTests(ITestOutputHelper output)
    {
        _output = output;
    }

    // ---------------------------------------------------------------------
    // Scenario result
    // ---------------------------------------------------------------------

    private sealed class ScenarioResult
    {
        public WorldState World = null!;
        public long InitialCopperMg;
        public long InitialSilverMg;
        public long CumulativeMelt;
        public long CumulativeMint;
        public long CumulativeVoyages;
        public long MonsoonLockChecks;
        public long MonsoonLockViolations;
        public long FogChecks;
        public long FogViolations;
        public long NingboCopperMgPerWen;
        public long NagasakiCopperStockMg;
        public long CopperErrorMg;
        public long SilverErrorMg;
        public List<string> TableRows = new();
    }

    // ---------------------------------------------------------------------
    // World construction
    // ---------------------------------------------------------------------

    private static (WorldState World, DayTickEngine Engine, long HouseAId, long HouseBId, long ShipId) BuildWorld(int seed)
    {
        var cal = LunarCalendar.Load();
        var clock = new LunarClock(cal, StartYear);
        var monsoon = MonsoonGraph.Load();
        var upkeep = UpkeepCatalog.Load();
        var ports = PortCatalog.Load();

        var world = new WorldState(clock, monsoon);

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

        // --- Market nodes with an initial copper price ---
        world.MarketFor("ningbo_zhapu").CopperMgPerWen = 2000;
        world.MarketFor("nagasaki").CopperMgPerWen = 2000;

        // --- Issue a shinpai for house A ---
        world.Policy.IssueShinpai(houseA.HouseId.ToString(), 12, world.Clock.Tick);

        var engine = new DayTickEngine(world, upkeep, ports);
        return (world, engine, houseA.HouseId, houseB.HouseId, ship.ShipId);
    }

    // ---------------------------------------------------------------------
    // Scenario runner
    // ---------------------------------------------------------------------

    private static ScenarioResult RunScenario(
        WorldState world,
        DayTickEngine engine,
        long houseAId,
        long houseBId,
        long shipId,
        int seed,
        int endYear,
        long? initialCopperOverride = null,
        long? initialSilverOverride = null)
    {
        var ship = world.Ships[shipId];
        var houseA = world.Houses[houseAId];
        var houseB = world.Houses[houseBId];
        var ningbo = world.MarketFor("ningbo_zhapu");
        var nagasaki = world.MarketFor("nagasaki");
        var intel = world.IntelFor(houseAId);

        long initialCopper = initialCopperOverride ?? world.AuditTotalCopperMg();
        long initialSilver = initialSilverOverride ?? TotalSilverMg(world);

        long prevMeltLoss = world.MetalAudit.CopperMeltFireLossMg;
        long prevMintLoss = world.MetalAudit.CopperMintLossMg;

        long meltCount = 0;
        long mintCount = 0;
        long voyages = 0;
        long monsoonChecks = 0;
        long monsoonViolations = 0;
        long fogChecks = 0;
        long fogViolations = 0;
        long nagasakiDepartureTick = 0;

        var rows = new List<string>();
        int lastProbeYear = -1;

        bool prevSailing = ship.IsSailing;
        string prevPort = ship.CurrentPortId;

        int guard = 0;
        while (world.Clock.CurrentDate.Year < endYear && guard < 30000)
        {
            guard++;
            int year = world.Clock.CurrentDate.Year;
            int month = world.Clock.CurrentDate.Month;

            // Renew the shinpai at the start of each lunar year.
            if (month == 1 && world.Clock.CurrentDate.Day == 1)
            {
                world.Policy.IssueShinpai(houseAId.ToString(), 12, world.Clock.Tick);
            }

            // Trading: if the ship is in port and the month is open, enqueue a sail.
            if (!ship.IsSailing)
            {
                if (ship.CurrentPortId == "ningbo_zhapu" && month >= 4 && month <= 6)
                {
                    world.Commands.Enqueue(new SailCommand(shipId, "ningbo_to_nagasaki"));
                }
                else if (ship.CurrentPortId == "nagasaki" && month >= 9 && month <= 11)
                {
                    world.Commands.Enqueue(new SailCommand(shipId, "nagasaki_to_ningbo"));
                }
            }

            // Monsoon-lock probe: once per year, when the ship is at Ningbo in month 10
            // (closed for ningbo->nagasaki), enqueue a sail and verify it is rejected.
            if (ship.CurrentPortId == "ningbo_zhapu" && month == 10 && lastProbeYear != year)
            {
                lastProbeYear = year;
                monsoonChecks++;
                world.Commands.Enqueue(new SailCommand(shipId, "ningbo_to_nagasaki"));
            }

            // Advance one day.
            engine.AdvanceOneDay();

            // Detect arrival.
            bool arrived = prevSailing && !ship.IsSailing;
            if (arrived)
            {
                if (ship.CurrentPortId == "nagasaki")
                {
                    HandleNagasakiArrival(world, ship, houseA, houseB, year);
                }
                else if (ship.CurrentPortId == "ningbo_zhapu")
                {
                    voyages++;
                    UnloadCopperToNingbo(world, ship, houseA);
                    // Intel was delivered on arrival; reset the departure tick so the
                    // information-fog check does not leak into the next outbound leg.
                    nagasakiDepartureTick = 0;
                }
            }

            // Detect departure from Nagasaki (carry intel, record departure tick).
            if (prevPort == "nagasaki" && !prevSailing && ship.IsSailing)
            {
                nagasakiDepartureTick = world.Clock.Tick;
                ship.CarriedIntel.Add(new IntelEntry(
                    "nagasaki",
                    "copper_ingot",
                    nagasaki.CopperMgPerWen,
                    world.Clock.Tick,
                    shipId,
                    0));
            }

            // Monsoon-lock check: if we probed this tick, the ship must still be in port.
            if (lastProbeYear == year && month == 10 && prevPort == "ningbo_zhapu" && !prevSailing)
            {
                if (ship.IsSailing)
                {
                    monsoonViolations++;
                }
            }

            // Information-fog check: while at sea carrying intel, the house cache must
            // not yet hold an entry delivered at or after the departure tick.
            if (ship.IsSailing && nagasakiDepartureTick > 0)
            {
                fogChecks++;
                var entry = intel.TryGet("nagasaki", "copper_ingot");
                if (entry is not null && entry.DeliveredTick >= nagasakiDepartureTick)
                {
                    fogViolations++;
                }
            }

            // Track cumulative melt / mint event counts via ledger deltas.
            if (world.MetalAudit.CopperMeltFireLossMg > prevMeltLoss)
            {
                meltCount++;
                prevMeltLoss = world.MetalAudit.CopperMeltFireLossMg;
            }
            if (world.MetalAudit.CopperMintLossMg > prevMintLoss)
            {
                mintCount++;
                prevMintLoss = world.MetalAudit.CopperMintLossMg;
            }

            // Diagnostic row every 5 lunar years (first day of the year).
            if (year % 5 == 0 && world.Clock.CurrentDate.Month == 1 && world.Clock.CurrentDate.Day == 1)
            {
                rows.Add(FormatRow(world, ningbo, nagasaki, houseB, meltCount, mintCount, voyages, initialCopper, initialSilver));
            }

            prevSailing = ship.IsSailing;
            prevPort = ship.CurrentPortId;
        }

        // Final row.
        rows.Add(FormatRow(world, ningbo, nagasaki, houseB, meltCount, mintCount, voyages, initialCopper, initialSilver));

        return new ScenarioResult
        {
            World = world,
            InitialCopperMg = initialCopper,
            InitialSilverMg = initialSilver,
            CumulativeMelt = meltCount,
            CumulativeMint = mintCount,
            CumulativeVoyages = voyages,
            MonsoonLockChecks = monsoonChecks,
            MonsoonLockViolations = monsoonViolations,
            FogChecks = fogChecks,
            FogViolations = fogViolations,
            NingboCopperMgPerWen = ningbo.CopperMgPerWen,
            NagasakiCopperStockMg = NagasakiCopperStock(world, houseB),
            CopperErrorMg = world.AuditCopperErrorMg(initialCopper),
            SilverErrorMg = world.AuditSilverErrorMg(initialSilver),
            TableRows = rows,
        };
    }

    // ---------------------------------------------------------------------
    // Scenario helpers
    // ---------------------------------------------------------------------

    private static void HandleNagasakiArrival(WorldState world, Ship ship, TradingHouse houseA, TradingHouse houseB, int year)
    {
        // Copper-first: force 60% of the ship's copper into customs, create a debt.
        foreach (var stackId in world.Storage.GetStacksAt(ship.Hold).ToList())
        {
            if (world.Stacks.TryGetValue(stackId, out var stack) && stack.Good.Value == "copper_ingot")
            {
                long forced = stack.Quantity * 6000 / 10000;
                if (forced > 0)
                {
                    stack.RemoveQuantity(forced);
                    var customsCopper = new GoodStack(world.Ids.Next(), CopperIngot, forced, 10000);
                    world.Stacks[customsCopper.StackId] = customsCopper;
                    var customs = new StorageLocation(StorageKind.Warehouse, "customs_nagasaki");
                    world.Storage.RegisterStack(customsCopper, customs);
                    world.Policy.ExecuteCopperFirst(
                        houseA.HouseId.ToString(),
                        "customs_nagasaki",
                        customsCopper,
                        -1,
                        world.Clock.Tick,
                        30);
                }
                break;
            }
        }

        // Barter: house A offers silk, house B offers copper.
        DoBarterAtNagasaki(world, houseA, houseB, year);
    }

    private static void DoBarterAtNagasaki(WorldState world, TradingHouse houseA, TradingHouse houseB, int year)
    {
        // Phase shock (years 15-25): Nagasaki copper supply tightens, so house B
        // offers far less copper. This starves the Ningbo warehouse of copper and
        // drives CopperMgPerWen down, making private melt profitable.
        bool shock = year >= ShockStart && year < ShockEnd;
        long copperQty = shock ? 20000 : 60000;
        long silkQty = 1000;

        // House A escrows raw silk at the Nagasaki market counter.
        var silkStack = new GoodStack(world.Ids.Next(), RawSilk, silkQty, 10000);
        world.Stacks[silkStack.StackId] = silkStack;
        var nagasakiCounter = new StorageLocation(StorageKind.MarketCounter, "counter_nagasaki");
        world.Storage.RegisterStack(silkStack, nagasakiCounter);

        // House B escrows copper, sourced from its reserve at wh_nagasaki.
        GoodStack? copperReserve = null;
        foreach (var stackId in world.Storage.GetStacksAt(houseB.HomeWarehouse))
        {
            if (world.Stacks.TryGetValue(stackId, out var st) && st.Good.Value == "copper_ingot")
            {
                copperReserve = st;
                break;
            }
        }
        if (copperReserve is null || copperReserve.Quantity < copperQty)
        {
            return; // Not enough copper; skip this barter round.
        }
        copperReserve.RemoveQuantity(copperQty);
        var copperStack = new GoodStack(world.Ids.Next(), CopperIngot, copperQty, 10000);
        world.Stacks[copperStack.StackId] = copperStack;
        world.Storage.RegisterStack(copperStack, nagasakiCounter);

        // Place matching barter orders (numeraire = Japanese chogin, never transferred).
        var numeraire = KeichoChogin;
        var buyOrder = BarterOrder.Create(
            world.Ids.Next(), houseA.HouseId, OrderSide.Buy, RawSilk,
            nagasakiCounter, world.Clock.Tick, silkStack, CopperIngot, copperQty,
            numeraire, 100);
        var sellOrder = BarterOrder.Create(
            world.Ids.Next(), houseB.HouseId, OrderSide.Sell, CopperIngot,
            nagasakiCounter, world.Clock.Tick, copperStack, RawSilk, silkQty,
            numeraire, 100);

        world.Commands.Enqueue(new PlaceOrderCommand("nagasaki", buyOrder));
        world.Commands.Enqueue(new PlaceOrderCommand("nagasaki", sellOrder));
    }

    private static void UnloadCopperToNingbo(WorldState world, Ship ship, TradingHouse houseA)
    {
        foreach (var stackId in world.Storage.GetStacksAt(ship.Hold).ToList())
        {
            if (world.Stacks.TryGetValue(stackId, out var stack) && stack.Good.Value == "copper_ingot")
            {
                world.Storage.TransferStack(stackId, houseA.HomeWarehouse);
            }
        }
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

    private static long LotsCopper(WorldState world)
    {
        long total = 0;
        foreach (var lot in world.Lots.Values)
        {
            if (lot.Currency.Value.StartsWith("qing_zhizhi") ||
                lot.Currency.Value.StartsWith("qianlong") ||
                lot.Currency.Value.StartsWith("private_small") ||
                lot.Currency.Value.StartsWith("kan_ei"))
            {
                total += lot.Weight.Milligrams * lot.CopperPurity.Bps / 10000;
            }
        }
        return total;
    }

    private static long StacksCopper(WorldState world)
    {
        long total = 0;
        foreach (var stack in world.Stacks.Values)
        {
            if (stack.Good.Value == "copper_ingot")
            {
                total += stack.Quantity * stack.QualityBps / 10000;
            }
        }
        return total;
    }

    private static long NagasakiCopperStock(WorldState world, TradingHouse houseB)
    {
        long total = 0;
        foreach (var stackId in world.Storage.GetStacksAt(houseB.HomeWarehouse))
        {
            if (world.Stacks.TryGetValue(stackId, out var st) && st.Good.Value == "copper_ingot")
            {
                total += st.Quantity;
            }
        }
        return total;
    }

    private static string FormatRow(
        WorldState world,
        MarketNode ningbo,
        MarketNode nagasaki,
        TradingHouse houseB,
        long melt,
        long mint,
        long voyages,
        long initialCopper,
        long initialSilver)
    {
        long copperError = world.AuditCopperErrorMg(initialCopper);
        long silverError = world.AuditSilverErrorMg(initialSilver);
        return string.Format(
            "{0,5} | {1,6} | {2,6} | {3,8} | {4,6} | {5,6} | {6,6} | {7,8} | {8,8}",
            world.Clock.CurrentDate.Year,
            world.Clock.Tick,
            ningbo.CopperMgPerWen,
            NagasakiCopperStock(world, houseB),
            melt,
            mint,
            voyages,
            copperError,
            silverError);
    }

    // ---------------------------------------------------------------------
    // Test 1: the full gate — conservation, monsoon lock, information fog,
    //         and the diagnostic table.
    // ---------------------------------------------------------------------

    [Fact]
    public void FiftyYearGate_Conservation_MonsoonLock_InfoFog_AndTable()
    {
        const int seed = 7;
        var (world, engine, houseAId, houseBId, shipId) = BuildWorld(seed);
        var result = RunScenario(world, engine, houseAId, houseBId, shipId, seed, EndYear);

        // Print the diagnostic table.
        _output.WriteLine("农历年 | Tick | 宁波CopperMgPerWen | 长崎铜存量 | 累计私销 | 累计私铸 | 累计航次 | 铜误差mg | 银误差mg");
        foreach (var row in result.TableRows)
        {
            _output.WriteLine(row);
        }

        // Assertion 1: metal conservation — 0 mg error for copper and silver.
        Assert.Equal(0, result.CopperErrorMg);
        Assert.Equal(0, result.SilverErrorMg);

        // Assertion 2: monsoon lock — every closed-month sail was rejected.
        Assert.True(result.MonsoonLockChecks > 0, "Expected at least one monsoon-lock probe.");
        Assert.Equal(0, result.MonsoonLockViolations);

        // Assertion 3: information fog — intel never refreshed before arrival.
        Assert.True(result.FogChecks > 0, "Expected at least one information-fog check.");
        Assert.Equal(0, result.FogViolations);

        // The scenario must actually exercise melt, mint, and voyages.
        Assert.True(result.CumulativeMelt > 0, "Expected at least one private melt event.");
        Assert.True(result.CumulativeMint > 0, "Expected at least one private mint event.");
        Assert.True(result.CumulativeVoyages > 0, "Expected at least one completed voyage.");
    }

    // ---------------------------------------------------------------------
    // Test 2: determinism — same seed twice gives identical ComputeStateHash().
    // ---------------------------------------------------------------------

    [Fact]
    public void FiftyYearGate_Determinism_SameSeedTwice_IdenticalHash()
    {
        const int seed = 7;

        var (world1, engine1, a1, b1, s1) = BuildWorld(seed);
        var r1 = RunScenario(world1, engine1, a1, b1, s1, seed, EndYear);
        string hash1 = WorldStateSerializer.ComputeStateHash(r1.World);

        var (world2, engine2, a2, b2, s2) = BuildWorld(seed);
        var r2 = RunScenario(world2, engine2, a2, b2, s2, seed, EndYear);
        string hash2 = WorldStateSerializer.ComputeStateHash(r2.World);

        Assert.Equal(hash1, hash2);
        Assert.Equal(r1.CumulativeMelt, r2.CumulativeMelt);
        Assert.Equal(r1.CumulativeMint, r2.CumulativeMint);
        Assert.Equal(r1.CumulativeVoyages, r2.CumulativeVoyages);
    }

    // ---------------------------------------------------------------------
    // Test 3: determinism — save at year 25, load, continue to year 50, and
    //         match the one-shot 50-year hash.
    // ---------------------------------------------------------------------

    [Fact]
    public void FiftyYearGate_Determinism_SaveAtYear25_Load_MatchesOneShot()
    {
        const int seed = 7;
        const int saveYear = StartYear + 25; // 1690

        // One-shot 50-year run.
        var (worldA, engineA, aA, bA, sA) = BuildWorld(seed);
        var rA = RunScenario(worldA, engineA, aA, bA, sA, seed, EndYear);
        string oneShotHash = WorldStateSerializer.ComputeStateHash(rA.World);

        // Run to year 25, save, load, continue to year 50.
        var (worldB, engineB, aB, bB, sB) = BuildWorld(seed);
        var rB = RunScenario(worldB, engineB, aB, bB, sB, seed, saveYear);

        string json = WorldStateSerializer.Serialize(rB.World);
        var cal = LunarCalendar.Load();
        var monsoon = MonsoonGraph.Load();
        var loaded = WorldStateSerializer.Deserialize(json, cal, monsoon);
        var upkeep = UpkeepCatalog.Load();
        var ports = PortCatalog.Load();
        var loadedEngine = new DayTickEngine(loaded, upkeep, ports);

        // Diagnostic: verify the loaded world matches the saved world.
        string loadedHash = WorldStateSerializer.ComputeStateHash(loaded);
        _output.WriteLine($"Saved hash at year {saveYear}: {WorldStateSerializer.ComputeStateHash(rB.World)}");
        _output.WriteLine($"Loaded hash at year {saveYear}: {loadedHash}");
        _output.WriteLine($"One-shot initial copper: {rA.InitialCopperMg}, initial silver: {rA.InitialSilverMg}");
        _output.WriteLine($"One-shot hash at year {EndYear}: {oneShotHash}");

        // Pass the original initial copper/silver from the one-shot run so the
        // conservation formula uses the same baseline (year 1665) for both runs.
        var rC = RunScenario(loaded, loadedEngine, aB, bB, sB, seed, EndYear,
            rA.InitialCopperMg, rA.InitialSilverMg);
        string resumedHash = WorldStateSerializer.ComputeStateHash(rC.World);

        _output.WriteLine($"Resumed hash at year {EndYear}: {resumedHash}");

        // Diagnostic: compare production recipe state
        _output.WriteLine("=== Production Recipe State (One-shot) ===");
        foreach (var recipe in rA.World.Production.All)
        {
            _output.WriteLine($"  {recipe.Id}: NextRunTick={recipe.NextRunTick}, PeriodDays={recipe.PeriodDays}");
        }
        _output.WriteLine("=== Production Recipe State (Resumed) ===");
        foreach (var recipe in rC.World.Production.All)
        {
            _output.WriteLine($"  {recipe.Id}: NextRunTick={recipe.NextRunTick}, PeriodDays={recipe.PeriodDays}");
        }

        // If hashes differ, output detailed diagnostic comparison.
        if (oneShotHash != resumedHash)
        {
            _output.WriteLine("=== One-shot rows ===");
            foreach (var row in rA.TableRows) _output.WriteLine(row);
            _output.WriteLine("=== Resumed rows ===");
            foreach (var row in rC.TableRows) _output.WriteLine(row);

            // Compare key world state elements
            _output.WriteLine("=== World State Comparison ===");
            _output.WriteLine($"One-shot: Lots={rA.World.Lots.Count}, Stacks={rA.World.Stacks.Count}, Ships={rA.World.Ships.Count}, Houses={rA.World.Houses.Count}");
            _output.WriteLine($"Resumed:  Lots={rC.World.Lots.Count}, Stacks={rC.World.Stacks.Count}, Ships={rC.World.Ships.Count}, Houses={rC.World.Houses.Count}");
            
            // Compare ship state
            var shipA = rA.World.Ships[sA];
            var shipC = rC.World.Ships[sB];
            _output.WriteLine($"One-shot ship: Port={shipA.CurrentPortId}, Sailing={shipA.IsSailing}, Edge={shipA.CurrentEdge?.Id}, DaysAtSea={shipA.DaysAtSea}, HoldStacks={shipA.Hold.Id}");
            _output.WriteLine($"Resumed ship:  Port={shipC.CurrentPortId}, Sailing={shipC.IsSailing}, Edge={shipC.CurrentEdge?.Id}, DaysAtSea={shipC.DaysAtSea}, HoldStacks={shipC.Hold.Id}");
            
            // Compare market prices
            foreach (var portId in new[] { "ningbo_zhapu", "nagasaki" })
            {
                var m1 = rA.World.MarketFor(portId);
                var m2 = rC.World.MarketFor(portId);
                _output.WriteLine($"Market {portId}: One-shot CopperMgPerWen={m1.CopperMgPerWen}, Resumed={m2.CopperMgPerWen}");
            }
            
            // Compare ledger
            _output.WriteLine($"One-shot ledger: MeltLoss={rA.World.MetalAudit.CopperMeltFireLossMg}, MintLoss={rA.World.MetalAudit.CopperMintLossMg}, ExogCu={rA.World.MetalAudit.ExogenousCopperInflowMg}, ExogAg={rA.World.MetalAudit.ExogenousSilverInflowMg}, SinkCu={rA.World.MetalAudit.CopperConsumptionSinkMg}, SinkAg={rA.World.MetalAudit.SilverHoardingSinkMg}");
            _output.WriteLine($"Resumed ledger:  MeltLoss={rC.World.MetalAudit.CopperMeltFireLossMg}, MintLoss={rC.World.MetalAudit.CopperMintLossMg}, ExogCu={rC.World.MetalAudit.ExogenousCopperInflowMg}, ExogAg={rC.World.MetalAudit.ExogenousSilverInflowMg}, SinkCu={rC.World.MetalAudit.CopperConsumptionSinkMg}, SinkAg={rC.World.MetalAudit.SilverHoardingSinkMg}");
            
            // Compare lots
            _output.WriteLine("=== Lots Comparison ===");
            foreach (var lot in rA.World.Lots.Values.OrderBy(l => l.LotId))
            {
                var loc = rA.World.Storage.GetLotLocation(lot.LotId);
                _output.WriteLine($"  One-shot Lot {lot.LotId}: {lot.Currency.Value} Weight={lot.Weight.Milligrams} Nominal={lot.NominalValue.Count} Loc={loc.Kind}:{loc.Id}");
            }
            foreach (var lot in rC.World.Lots.Values.OrderBy(l => l.LotId))
            {
                var loc = rC.World.Storage.GetLotLocation(lot.LotId);
                _output.WriteLine($"  Resumed Lot {lot.LotId}: {lot.Currency.Value} Weight={lot.Weight.Milligrams} Nominal={lot.NominalValue.Count} Loc={loc.Kind}:{loc.Id}");
            }
            
            // Compare stacks
            _output.WriteLine("=== Stacks Comparison ===");
            foreach (var stack in rA.World.Stacks.Values.OrderBy(s => s.StackId))
            {
                var loc = rA.World.Storage.GetStackLocation(stack.StackId);
                _output.WriteLine($"  One-shot Stack {stack.StackId}: {stack.Good.Value} Qty={stack.Quantity} Loc={loc.Kind}:{loc.Id}");
            }
            foreach (var stack in rC.World.Stacks.Values.OrderBy(s => s.StackId))
            {
                var loc = rC.World.Storage.GetStackLocation(stack.StackId);
                _output.WriteLine($"  Resumed Stack {stack.StackId}: {stack.Good.Value} Qty={stack.Quantity} Loc={loc.Kind}:{loc.Id}");
            }

            // Compare IDs
            _output.WriteLine("=== ID Allocator Comparison ===");
            _output.WriteLine($"One-shot NextId: {rA.World.Ids.Current}");
            _output.WriteLine($"Resumed NextId: {rC.World.Ids.Current}");
        }

        Assert.Equal(oneShotHash, resumedHash);
    }

}
