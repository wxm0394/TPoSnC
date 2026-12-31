using System.Collections.Generic;
using System.Linq;
using Godot;
using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Campaign;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Data;
using SilverCopper.CoreSim.Intel;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Markets;
using SilverCopper.CoreSim.Navigation;
using SilverCopper.CoreSim.Policy;
using SilverCopper.CoreSim.Recipes;
using SilverCopper.CoreSim.Simulation;

namespace SilverCopper.GodotClient.Bridge;

public sealed record QuarterlyEconomicSeriesRecord(
    int LunarYear,
    int LunarMonth,
    long Tick,
    long NingboCopperMgPerWen,
    long NagasakiCopperStockMg,
    int WealthIdeologyValue,
    long CumulativePrivateMeltMg,
    long CumulativePrivateMintMg
);

/// <summary>
/// The single bridge between the Godot view layer and the headless CoreSim.
/// This is the ONLY place in the client that may reference SilverCopper.CoreSim.*.
/// It owns the authoritative WorldState, exposes command methods, steps the
/// DayTickEngine at a configurable pace, and pushes read-only DTO snapshots that
/// are cropped by the player house's information-fog permission (ARCHITECTURE.md §6, §9).
/// </summary>
public partial class SimulationBridge : Node
{
    // ---- Player identity (the Qing trading house at Ningbo) ----
    private const string PlayerHouseName = "QingHouse";
    private const string PlayerShipName = "ShinpaiShip";
    private const int StartYear = 1665;

    // ---- CoreSim authority ----
    private WorldState _world = null!;
    private DayTickEngine _engine = null!;
    private LunarCalendar _calendar = null!;
    private MonsoonGraph _monsoon = null!;
    private UpkeepCatalog _upkeep = null!;
    private PortCatalog _ports = null!;
    private CurrencyCatalog _currencies = null!;
    private GoodCatalog _goods = null!;

    private long _playerHouseId;
    private long _playerShipId;

    // ---- Step pacing ----
    private bool _running;
    private int _ticksPerSecond = 4;
    private double _accumulator;

    // ---- Endgame state ----
    private bool _isEndgame;

    /// <summary>
    /// Whether the game has entered endgame state (victory or defeat).
    /// When true, the EndgameScroll unlocks full global real-time review.
    /// </summary>
    public bool IsEndgame => _isEndgame;

    /// <summary>
    /// Enters endgame state (called when victory or defeat conditions are met).
    /// </summary>
    public void EnterEndgame() => _isEndgame = true;

    // ---- Event log (domain events surfaced to the view) ----
    private readonly List<EventLogDto> _eventLog = new();

    // ---- Price history for the chart ----
    private readonly List<PricePointDto> _priceHistory = new();

    // ---- Quarterly economic series for CSV export ----
    private readonly List<QuarterlyEconomicSeriesRecord> _quarterlySeries = new();

    /// <summary>
    /// Fired after each day tick with a fresh, fog-cropped snapshot.
    /// A plain C# event (not a Godot [Signal]) because WorldSnapshotDto is a
    /// custom record type that Godot's signal marshaller does not support.
    /// </summary>
    public event System.Action<WorldSnapshotDto>? SnapshotReady;

    /// <summary>Fired when a command is rejected by the core (e.g. closed monsoon month).</summary>
    public event System.Action<string>? CommandRejected;

    /// <summary>
    /// Helper to fire CommandRejected and return the reason.
    /// </summary>
    private string Reject(string reason)
    {
        CommandRejected?.Invoke(reason);
        return reason;
    }

    /// <summary>
    /// The most recent snapshot. Views read this on _Ready because the autoload's
    /// _Ready (which pushes the opening snapshot) runs before the main scene.
    /// </summary>
    public WorldSnapshotDto? LatestSnapshot { get; private set; }

    public override void _Ready()
    {
        _calendar = LunarCalendar.Load();
        _monsoon = MonsoonGraph.Load();
        _upkeep = UpkeepCatalog.Load();
        _ports = PortCatalog.Load();
        _currencies = CurrencyCatalog.Load();
        _goods = GoodCatalog.Load();

        BuildHistoricalOpening();
        PushSnapshot();
    }

    public override void _Process(double delta)
    {
        if (!_running)
        {
            return;
        }

        _accumulator += delta;
        double step = 1.0 / _ticksPerSecond;
        while (_accumulator >= step)
        {
            _accumulator -= step;
            StepOneDay();
        }
    }

    // ---------------------------------------------------------------------
    // Public command interface (called by the Controller layer)
    // ---------------------------------------------------------------------

    public void SetRunning(bool running) => _running = running;

    public bool IsRunning => _running;

    public void SetTicksPerSecond(int tps) => _ticksPerSecond = System.Math.Clamp(tps, 1, 60);

    public void StepOneDay()
    {
        _engine.AdvanceOneDay();
        PushSnapshot();
    }

    /// <summary>Advances until the lunar month changes (at least one day).</summary>
    public void StepOneMonth()
    {
        int startMonth = _world.Clock.CurrentDate.Month;
        int startYear = _world.Clock.CurrentDate.Year;
        int guard = 0;
        do
        {
            StepOneDay();
            guard++;
        }
        while (guard < 40 &&
               _world.Clock.CurrentDate.Month == startMonth &&
               _world.Clock.CurrentDate.Year == startYear);
    }

    /// <summary>Advances one season (three lunar months).</summary>
    public void StepOneSeason()
    {
        for (int i = 0; i < 3; i++)
        {
            StepOneMonth();
        }
    }

    /// <summary>
    /// Enqueues a sail command. Returns a human-readable rejection reason if the
    /// core refuses (closed monsoon month, no shinpai, already sailing), else null.
    /// </summary>
    public string? EnqueueSail(string routeId)
    {
        var ship = _world.Ships[_playerShipId];
        if (ship.IsSailing)
        {
            return Reject("商船已在航，无法再次出航。");
        }

        var route = _monsoon.All.FirstOrDefault(r => r.Id == routeId);
        if (route is null)
        {
            return Reject($"未知航线：{routeId}。");
        }
        int month = _world.Clock.CurrentDate.Month;

        if (!route.IsOpenInMonth(month))
        {
            return Reject($"闭风月：{route.From}→{route.To} 当前农历{month}月不开放。");
        }

        if (route.RequiresShinpai && !_world.Policy.CanEnterNagasaki(_playerHouseId.ToString(), _world.Clock.Tick))
        {
            return Reject("无有效信牌，无法进入长崎。");
        }

        _world.Commands.Enqueue(new SailCommand(_playerShipId, routeId));
        return null;
    }

    /// <summary>Transfers a currency lot between the ship hold and a warehouse.</summary>
    public string? EnqueueTransferLot(long lotId, string targetLocationId)
    {
        if (!_world.Lots.ContainsKey(lotId))
        {
            return Reject($"批次 {lotId} 不存在。");
        }

        var target = ResolveLocation(targetLocationId);
        if (target is null)
        {
            return Reject($"目标仓库 {targetLocationId} 不存在。");
        }

        _world.Commands.Enqueue(new TransferLotCommand(lotId, targetLocationId));
        return null;
    }

    /// <summary>Transfers a good stack between the ship hold and a warehouse.</summary>
    public string? EnqueueTransferStack(long stackId, string targetLocationId)
    {
        if (!_world.Stacks.TryGetValue(stackId, out var stack))
        {
            return Reject($"货物堆 {stackId} 不存在。");
        }

        var target = ResolveLocation(targetLocationId);
        if (target is null)
        {
            return Reject($"目标仓库 {targetLocationId} 不存在。");
        }

        if (target.Value.Kind == StorageKind.ShipHold)
        {
            var ship = System.Linq.Enumerable.FirstOrDefault(_world.Ships.Values, s => s.Hold.Equals(target.Value));
            if (ship is not null && !ship.CanAcceptStack(_world.Storage, _world.Lots, _world.Stacks, stack))
            {
                return Reject("船舱超载或格位不足。");
            }
        }

        _world.Commands.Enqueue(new TransferStackCommand(stackId, targetLocationId));
        return null;
    }

    /// <summary>Requests a new shinpai for the player house.</summary>
    public string? EnqueueRequestShinpai()
    {
        _world.Commands.Enqueue(new RequestShinpaiCommand(_playerHouseId));
        return null;
    }

    /// <summary>Submits a memorial (经世策论) to influence ideology and reputation.</summary>
    public string? EnqueueSubmitMemorial(string memorialId)
    {
        _world.Commands.Enqueue(new SubmitMemorialCommand(memorialId));
        return null;
    }

    /// <summary>
    /// Places a currency-delivery order (buy: escrow a lot for goods; sell: escrow
    /// a good stack for currency). The order is enqueued and cleared next day tick.
    /// </summary>
    public string? EnqueuePlaceCurrencyOrder(
        string portId,
        bool isBuy,
        long escrowLotId,
        long escrowStackId,
        string goodId,
        long quantity,
        long pricePerUnitCount)
    {
        var node = _world.MarketFor(portId);
        var good = new GoodId(goodId);
        var escrowLocation = new StorageLocation(StorageKind.MarketCounter, $"counter_{portId}");

        if (isBuy)
        {
            if (!_world.Lots.TryGetValue(escrowLotId, out var lot))
            {
                return Reject($"批次 {escrowLotId} 不存在。");
            }

            _world.Storage.TransferLot(escrowLotId, escrowLocation);

            var order = CurrencyDeliveryOrder.Buy(
                _world.Ids.Next(), _playerHouseId, good, escrowLocation, _world.Clock.Tick,
                lot, quantity, new NominalAmount(lot.Currency, pricePerUnitCount));
            _world.Commands.Enqueue(new PlaceOrderCommand(portId, order));
        }
        else
        {
            if (!_world.Stacks.TryGetValue(escrowStackId, out var stack))
            {
                return Reject($"货物堆 {escrowStackId} 不存在。");
            }

            _world.Storage.TransferStack(escrowStackId, escrowLocation);

            var order = CurrencyDeliveryOrder.Sell(
                _world.Ids.Next(), _playerHouseId, good, escrowLocation, _world.Clock.Tick,
                stack, quantity, new NominalAmount(QingWenyin, pricePerUnitCount));
            _world.Commands.Enqueue(new PlaceOrderCommand(portId, order));
        }

        return null;
    }

    /// <summary>
    /// Places a barter order (代物替). Both sides escrow a GoodStack; a currency is
    /// used only as a pricing numeraire and is never transferred.
    /// </summary>
    public string? EnqueuePlaceBarterOrder(
        string portId,
        bool isBuy,
        long escrowStackId,
        string wantsGoodId,
        long wantsQuantity,
        long numerairePerUnit)
    {
        if (!_world.Stacks.TryGetValue(escrowStackId, out var stack))
        {
            return Reject($"货物堆 {escrowStackId} 不存在。");
        }

        var node = _world.MarketFor(portId);
        var escrowLocation = new StorageLocation(StorageKind.MarketCounter, $"counter_{portId}");
        var wantsGood = new GoodId(wantsGoodId);

        _world.Storage.TransferStack(escrowStackId, escrowLocation);

        var order = BarterOrder.Create(
            _world.Ids.Next(), _playerHouseId,
            isBuy ? OrderSide.Buy : OrderSide.Sell,
            stack.Good, escrowLocation, _world.Clock.Tick,
            stack, wantsGood, wantsQuantity,
            KeichoChogin, numerairePerUnit);

        _world.Commands.Enqueue(new PlaceOrderCommand(portId, order));
        return null;
    }

    /// <summary>Saves the world to a JSON file under user://saves/.</summary>
    public string SaveWorld(string fileName)
    {
        string json = WorldStateSerializer.Serialize(_world);
        string dir = ProjectSettings.GlobalizePath("user://saves");
        System.IO.Directory.CreateDirectory(dir);
        string path = System.IO.Path.Combine(dir, fileName);
        System.IO.File.WriteAllText(path, json);
        return path;
    }

    /// <summary>Loads a world from a JSON file under user://saves/.</summary>
    public string? LoadWorld(string fileName)
    {
        string dir = ProjectSettings.GlobalizePath("user://saves");
        string path = System.IO.Path.Combine(dir, fileName);
        if (!System.IO.File.Exists(path))
        {
            return $"存档不存在：{path}";
        }

        string json = System.IO.File.ReadAllText(path);
        _world = WorldStateSerializer.Deserialize(json, _calendar, _monsoon);
        _engine = new DayTickEngine(_world, _upkeep, _ports);
        _playerHouseId = _world.Houses.Values.First(h => h.Name == PlayerHouseName).HouseId;
        _playerShipId = _world.Ships.Values.First(s => s.Name == PlayerShipName).ShipId;
        _eventLog.Clear();
        _priceHistory.Clear();
        PushSnapshot();
        return null;
    }

    // ---------------------------------------------------------------------
    // Historical opening (same source as the Phase-3 gate test, seed 7)
    // ---------------------------------------------------------------------

    private void BuildHistoricalOpening()
    {
        var clock = new LunarClock(_calendar, StartYear);
        _world = new WorldState(clock, _monsoon, historicalEvents: HistoricalEventCatalog.Load());

        // Set up campaign: player is an Imperial Merchant (内务府官商)
        _world.PlayerIdentity = PlayerIdentityCatalog.ImperialMerchant;
        _world.CurrentQuota = new AnnualCopperQuota(
            StartYear,
            AnnualCopperQuota.CalculateRequiredCopperMg(StartYear));

        // House A: the Qing trading house at Ningbo (the player).
        var houseA = new TradingHouse(
            _world.Ids.Next(), PlayerHouseName,
            new StorageLocation(StorageKind.Warehouse, "wh_ningbo"));
        _world.Houses[houseA.HouseId] = houseA;
        _playerHouseId = houseA.HouseId;

        // House B: the Nagasaki counterparty (Japanese copper supplier).
        var houseB = new TradingHouse(
            _world.Ids.Next(), "NagasakiHouse",
            new StorageLocation(StorageKind.Warehouse, "wh_nagasaki"));
        _world.Houses[houseB.HouseId] = houseB;

        // The shinpai ship, home-ported at Ningbo.
        var ship = new Ship(
            _world.Ids.Next(), PlayerShipName, houseA.HouseId,
            new StorageLocation(StorageKind.ShipHold, "hold_ship"), "ningbo_zhapu", 20, 500000000);
        _world.Ships[ship.ShipId] = ship;
        _playerShipId = ship.ShipId;

        // Huangqian: 5 lots, 10 g each, 70% copper, nominal 10 wen.
        for (int i = 0; i < 5; i++)
        {
            var lot = new CurrencyLot(
                _world.Ids.Next(), Huangqian,
                new MassMg(10000), new PurityBps(0), new PurityBps(7000),
                new NominalAmount(Huangqian, 10));
            _world.Lots[lot.LotId] = lot;
            _world.Storage.RegisterLot(lot, houseA.HomeWarehouse);
        }

        // Qianlong: 2 lots, 10 g each, 50% copper, nominal 10 wen.
        for (int i = 0; i < 2; i++)
        {
            var lot = new CurrencyLot(
                _world.Ids.Next(), Qianlong,
                new MassMg(10000), new PurityBps(0), new PurityBps(5000),
                new NominalAmount(Qianlong, 10));
            _world.Lots[lot.LotId] = lot;
            _world.Storage.RegisterLot(lot, houseA.HomeWarehouse);
        }

        // Copper ingot at Ningbo warehouse (mintable at high price).
        var copperIngot = new GoodStack(_world.Ids.Next(), CopperIngot, 120000, 10000);
        _world.Stacks[copperIngot.StackId] = copperIngot;
        _world.Storage.RegisterStack(copperIngot, houseA.HomeWarehouse);

        // Silver lots at Ningbo warehouse (conserved, never melted).
        for (int i = 0; i < 2; i++)
        {
            var qing = new CurrencyLot(
                _world.Ids.Next(), QingWenyin,
                new MassMg(37300), new PurityBps(9350), new PurityBps(650),
                new NominalAmount(QingWenyin, 1));
            _world.Lots[qing.LotId] = qing;
            _world.Storage.RegisterLot(qing, houseA.HomeWarehouse);
        }
        for (int i = 0; i < 2; i++)
        {
            var chogin = new CurrencyLot(
                _world.Ids.Next(), KeichoChogin,
                new MassMg(3750), new PurityBps(8000), new PurityBps(2000),
                new NominalAmount(KeichoChogin, 1));
            _world.Lots[chogin.LotId] = chogin;
            _world.Storage.RegisterLot(chogin, houseA.HomeWarehouse);
        }

        // Raw silk at Ningbo warehouse (export good).
        var silk = new GoodStack(_world.Ids.Next(), RawSilk, 20000, 10000);
        _world.Stacks[silk.StackId] = silk;
        _world.Storage.RegisterStack(silk, houseA.HomeWarehouse);

        // Nagasaki copper reserve (house B).
        var nagasakiCopper = new GoodStack(_world.Ids.Next(), CopperIngot, 500000, 10000);
        _world.Stacks[nagasakiCopper.StackId] = nagasakiCopper;
        _world.Storage.RegisterStack(nagasakiCopper, houseB.HomeWarehouse);

        // Ship cargo: raw silk + copper (for copper-first) + provisions.
        var shipSilk = new GoodStack(_world.Ids.Next(), RawSilk, 5000, 10000);
        _world.Stacks[shipSilk.StackId] = shipSilk;
        _world.Storage.RegisterStack(shipSilk, ship.Hold);

        var shipCopper = new GoodStack(_world.Ids.Next(), CopperIngot, 50000, 10000);
        _world.Stacks[shipCopper.StackId] = shipCopper;
        _world.Storage.RegisterStack(shipCopper, ship.Hold);

        var provisions = new GoodStack(_world.Ids.Next(), Provisions, 2000, 10000);
        _world.Stacks[provisions.StackId] = provisions;
        _world.Storage.RegisterStack(provisions, ship.Hold);

        // Market nodes with an initial copper price for all 6 ports.
        _world.MarketFor("ningbo_zhapu").CopperMgPerWen = 2000;
        _world.MarketFor("nagasaki").CopperMgPerWen = 2000;
        _world.MarketFor("manila").CopperMgPerWen = 2000;
        _world.MarketFor("canton_macau").CopperMgPerWen = 2000;
        _world.MarketFor("kyakhta").CopperMgPerWen = 2000;
        _world.MarketFor("ryukyu_annam").CopperMgPerWen = 2000;

        // NPC caravans for the 4 new ports (autonomous trade agents).
        var caravan1 = new CaravanAgent(_world.Ids.Next(), "CantonCaravan",
            new StorageLocation(StorageKind.Warehouse, "wh_canton"), "canton_macau");
        _world.Caravans[caravan1.CaravanId] = caravan1;
        var caravan2 = new CaravanAgent(_world.Ids.Next(), "KyakhtaCaravan",
            new StorageLocation(StorageKind.Warehouse, "wh_kyakhta"), "kyakhta");
        _world.Caravans[caravan2.CaravanId] = caravan2;
        var caravan3 = new CaravanAgent(_world.Ids.Next(), "RyukyuCaravan",
            new StorageLocation(StorageKind.Warehouse, "wh_ryukyu"), "ryukyu_annam");
        _world.Caravans[caravan3.CaravanId] = caravan3;
        var caravan4 = new CaravanAgent(_world.Ids.Next(), "ManilaCaravan",
            new StorageLocation(StorageKind.Warehouse, "wh_manila"), "manila");
        _world.Caravans[caravan4.CaravanId] = caravan4;

        // Issue a shinpai for house A.
        _world.Policy.IssueShinpai(houseA.HouseId.ToString(), 12, _world.Clock.Tick);

        _engine = new DayTickEngine(_world, _upkeep, _ports);

        CaptureQuarterlySnapshotIfNeeded();
    }

    // ---------------------------------------------------------------------
    // Snapshot building (info-fog cropped)
    // ---------------------------------------------------------------------

    private void PushSnapshot()
    {
        var clock = new ClockDto(
            _world.Clock.CurrentDate.Year,
            _world.Clock.CurrentDate.Month,
            _world.Clock.CurrentDate.IsLeap,
            _world.Clock.CurrentDate.Day,
            _world.Clock.Tick);

        var prices = BuildPrices();
        var lots = BuildLots();
        var stacks = BuildStacks();
        var routes = BuildRoutes();
        var ships = BuildShips();
        var crisisBanners = BuildCrisisBanners();

        long copperAudit = _world.AuditTotalCopperMg();
        long silverAudit = TotalSilverMg();

        var playerIdentity = BuildPlayerIdentity();
        var currentQuota = BuildCurrentQuota();
        var reputation = BuildReputation();
        var wealthIdeology = BuildWealthIdeology();
        var availableMemorials = BuildAvailableMemorials();
        var debtContracts = BuildDebtContracts();
        var policy = BuildPolicySnapshot();
        var presentation = BuildPresentation(clock.Month, crisisBanners, lots, policy);

        var snapshot = new WorldSnapshotDto(
            clock, prices, lots, stacks, routes, ships,
            _eventLog.ToList(), crisisBanners, copperAudit, silverAudit,
            playerIdentity, currentQuota, reputation, wealthIdeology, availableMemorials,
            debtContracts,
            _isEndgame,
            policy,
            presentation);

        LatestSnapshot = snapshot;
        CaptureQuarterlySnapshotIfNeeded();
        SnapshotReady?.Invoke(snapshot);
    }

    private void CaptureQuarterlySnapshotIfNeeded()
    {
        int year = _world.Clock.CurrentDate.Year;
        int month = _world.Clock.CurrentDate.Month;
        int day = _world.Clock.CurrentDate.Day;

        // Record on day 1 of months 1, 4, 7, 10 (or first tick)
        if (day == 1 && (month - 1) % 3 == 0)
        {
            if (!_quarterlySeries.Any(r => r.LunarYear == year && r.LunarMonth == month))
            {
                long nagasakiCopper = 0;
                foreach (var stack in _world.Stacks.Values)
                {
                    if (stack.Good.Value == "copper_ingot")
                    {
                        var loc = _world.Storage.GetStackLocation(stack.StackId);
                        if (loc.Id.Contains("nagasaki", System.StringComparison.OrdinalIgnoreCase))
                        {
                            nagasakiCopper += stack.Quantity;
                        }
                    }
                }

                long ningboPrice = _world.MarketFor("ningbo_zhapu").CopperMgPerWen;
                _quarterlySeries.Add(new QuarterlyEconomicSeriesRecord(
                    year,
                    month,
                    _world.Clock.Tick,
                    ningboPrice,
                    nagasakiCopper,
                    _world.WealthIdeology.Value,
                    _world.MetalAudit.CopperMeltFireLossMg,
                    _world.MetalAudit.CopperMintLossMg
                ));
            }
        }
    }

    /// <summary>
    /// Exports the quarterly economic series to UTF-8 CSV under user://exports/ or a specified directory.
    /// Columns: [农历年, 月, Tick, 宁波CopperMgPerWen, 长崎铜存量, 财富观天平值, 累计私销, 累计私铸]
    /// </summary>
    public string ExportQuarterlyCsv(string? customPath = null)
    {
        var lines = new List<string>
        {
            "农历年,月,Tick,宁波CopperMgPerWen,长崎铜存量,财富观天平值,累计私销,累计私铸"
        };

        foreach (var rec in _quarterlySeries)
        {
            lines.Add($"{rec.LunarYear},{rec.LunarMonth},{rec.Tick},{rec.NingboCopperMgPerWen},{rec.NagasakiCopperStockMg},{rec.WealthIdeologyValue},{rec.CumulativePrivateMeltMg},{rec.CumulativePrivateMintMg}");
        }

        string exportDir;
        if (!string.IsNullOrWhiteSpace(customPath))
        {
            exportDir = System.IO.Path.GetDirectoryName(customPath) ?? customPath;
        }
        else
        {
            exportDir = System.IO.Path.Combine(OS.GetUserDataDir(), "exports");
        }

        if (!System.IO.Directory.Exists(exportDir))
        {
            System.IO.Directory.CreateDirectory(exportDir);
        }

        string filePath = customPath ?? System.IO.Path.Combine(exportDir, $"economic_series_{System.DateTime.Now:yyyyMMdd_HHmmss}.csv");
        System.IO.File.WriteAllLines(filePath, lines, System.Text.Encoding.UTF8);
        GD.Print($"[SimulationBridge] Exported economic CSV to: {filePath}");
        return filePath;
    }

    private PlayerIdentityDto? BuildPlayerIdentity()
    {
        if (_world.PlayerIdentity is null)
        {
            return null;
        }

        return new PlayerIdentityDto(
            _world.PlayerIdentity.Id,
            _world.PlayerIdentity.Name,
            _world.PlayerIdentity.Kind.ToString(),
            _world.PlayerIdentity.StartingPort,
            _world.PlayerIdentity.StartingCopperMg,
            _world.PlayerIdentity.StartingSilverMg,
            _world.PlayerIdentity.StartingShinpaiQuota,
            _world.PlayerIdentity.MustMeetAnnualCopperQuota,
            !_world.PlayerIdentity.CanAccessNagasakiDirectly,
            _world.PlayerIdentity.Description);
    }

    private AnnualCopperQuotaDto? BuildCurrentQuota()
    {
        if (_world.CurrentQuota is null)
        {
            return null;
        }

        return new AnnualCopperQuotaDto(
            _world.CurrentQuota.Year,
            _world.CurrentQuota.RequiredCopperMg,
            _world.CurrentQuota.DeliveredCopperMg,
            _world.CurrentQuota.IsSettled,
            _world.CurrentQuota.IsMet);
    }

    private FourClassReputationDto BuildReputation()
    {
        return new FourClassReputationDto(
            _world.Reputation.GetCurrentClassName(),
            _world.Reputation.ReputationPoints,
            _world.Reputation.TotalTradeVolumeMg,
            _world.Reputation.MemorialsSubmitted,
            _world.Reputation.CrisesResolved);
    }

    private WealthIdeologyDto BuildWealthIdeology()
    {
        return new WealthIdeologyDto(
            _world.WealthIdeology.Value,
            _world.WealthIdeology.GetLabel(),
            _world.WealthIdeology.GetDescription(),
            _world.WealthIdeology.RicePriceMgPerShi,
            _world.WealthIdeology.SilverScarcityIndex);
    }

    private List<MemorialDto> BuildAvailableMemorials()
    {
        var result = new List<MemorialDto>();
        int currentYear = _world.Clock.CurrentDate.Year;
        
        foreach (var memorial in _world.MemorialCatalog.All)
        {
            result.Add(new MemorialDto(
                memorial.Id,
                memorial.Name,
                memorial.Author,
                memorial.Year,
                memorial.IdeologyEffect,
                memorial.ReputationEffect,
                memorial.Description,
                memorial.Content,
                memorial.Year <= currentYear));
        }
        
        return result;
    }

    private List<DebtContractDto> BuildDebtContracts()
    {
        var result = new List<DebtContractDto>();
        long currentTick = _world.Clock.Tick;

        foreach (var debt in _world.Policy.Debts.Values)
        {
            long daysRemaining = debt.DueTick - currentTick;
            result.Add(new DebtContractDto(
                debt.Id,
                debt.CreditorHouseId,
                debt.DebtorOfficeId,
                debt.PromisedLotId,
                debt.DueTick,
                daysRemaining,
                debt.IsSettled,
                debt.IsOverdue));
        }

        return result;
    }

    private PolicySnapshotDto BuildPolicySnapshot()
    {
        var ps = _world.PolicyState;
        var ma = _world.MetalAudit;
        return new PolicySnapshotDto(
            ps.AnnualShinpaiQuota,
            ps.NagasakiCopperExportCapMg,
            ps.RequireSeafoodBarterForCopper,
            ps.CopperFirstOfficialRatioPct,
            ps.QingStandardCashWeightMg,
            ps.GenrokuChoginSilverPurityBpsOverride,
            ps.HoeiSilverPurityBpsOverride,
            ps.QianlongTinBpsOverride,
            ps.QianlongPrivateMeltWedgeBpsOverride,
            ma.CopperMeltFireLossMg,
            ma.CopperMintLossMg);
    }

    private static readonly Dictionary<string, string> PortDisplayNames = new(System.StringComparer.OrdinalIgnoreCase)
    {
        ["ningbo_zhapu"] = "宁波/乍浦",
        ["nagasaki"] = "长崎",
        ["manila"] = "马尼拉",
        ["canton_macau"] = "广州/澳门",
        ["kyakhta"] = "恰克图",
        ["ryukyu_annam"] = "琉球/安南",
    };

    private static readonly Dictionary<string, HashSet<string>> PortWarehouseIds = new(System.StringComparer.OrdinalIgnoreCase)
    {
        ["ningbo_zhapu"] = new(System.StringComparer.OrdinalIgnoreCase) { "ningbo_zhapu", "wh_ningbo", "wh_ningbo_zhapu", "customs_ningbo", "ningbo_warehouse" },
        ["nagasaki"] = new(System.StringComparer.OrdinalIgnoreCase) { "nagasaki", "wh_nagasaki", "nagasaki_warehouse" },
        ["manila"] = new(System.StringComparer.OrdinalIgnoreCase) { "manila", "wh_manila", "manila_warehouse" },
        ["canton_macau"] = new(System.StringComparer.OrdinalIgnoreCase) { "canton_macau", "wh_canton", "wh_canton_macau", "wh_macau", "canton_warehouse" },
        ["kyakhta"] = new(System.StringComparer.OrdinalIgnoreCase) { "kyakhta", "wh_kyakhta", "kyakhta_warehouse" },
        ["ryukyu_annam"] = new(System.StringComparer.OrdinalIgnoreCase) { "ryukyu_annam", "wh_ryukyu", "wh_ryukyu_annam", "wh_annam", "ryukyu_warehouse" },
    };

    private WorldPresentationDto BuildPresentation(
        int lunarMonth,
        IReadOnlyList<CrisisBannerDto> crisisBanners,
        IReadOnlyList<LotDto> lots,
        PolicySnapshotDto policy)
    {
        bool summerSW = _monsoon.All.Any(r => r.Id == "ningbo_to_nagasaki" && r.IsOpenInMonth(lunarMonth));
        bool winterNE = _monsoon.All.Any(r => r.Id == "nagasaki_to_ningbo" && r.IsOpenInMonth(lunarMonth));
        var season = summerSW
            ? MonsoonSeasonDto.SummerSouthwest
            : (winterNE ? MonsoonSeasonDto.WinterNortheast : MonsoonSeasonDto.ClosedDetention);
        string monsoonLabel = season switch
        {
            MonsoonSeasonDto.SummerSouthwest => "4-6月西南季风",
            MonsoonSeasonDto.WinterNortheast => "9-11月东北季风",
            _ => "封航避风期",
        };

        bool isCrisis = crisisBanners.Any(c => c.Severity >= 0.6);
        int quota = policy.AnnualShinpaiQuota;
        int harborShips = quota >= 100 ? 4 : (quota >= 70 ? 3 : (quota > 30 ? 2 : 1));
        bool nagasakiLockdown = quota <= 30;

        int defaultKeichoBps = _currencies.Get(KeichoChogin).DefaultSilverPurity.Bps;
        int defaultQingSilverBps = _currencies.Get(QingWenyin).DefaultSilverPurity.Bps;

        var portStates = new Dictionary<string, PortViewStateDto>(System.StringComparer.OrdinalIgnoreCase);
        foreach (var kvp in PortDisplayNames)
        {
            string portId = kvp.Key;
            string displayName = kvp.Value;
            bool isNagasaki = string.Equals(portId, "nagasaki", System.StringComparison.OrdinalIgnoreCase);

            int purityBps;
            string purityLabel;
            if (isNagasaki)
            {
                if (policy.HoeiSilverPurityBpsOverride >= 0)
                {
                    purityBps = policy.HoeiSilverPurityBpsOverride;
                    purityLabel = $"宝永四宝银 {purityBps / 100.0:0.##}%";
                }
                else if (policy.GenrokuChoginSilverPurityBpsOverride >= 0)
                {
                    purityBps = policy.GenrokuChoginSilverPurityBpsOverride;
                    purityLabel = $"元禄丁银 {purityBps / 100.0:0.##}%";
                }
                else
                {
                    purityBps = defaultKeichoBps;
                    purityLabel = $"庆长丁银 {purityBps / 100.0:0.##}%";
                }
            }
            else
            {
                long totalWeight = 0;
                long weightedPurity = 0;
                var allowedLocs = PortWarehouseIds[portId];
                foreach (var lot in lots)
                {
                    if (allowedLocs.Contains(lot.LocationId) && lot.SilverPurityBps > 0)
                    {
                        totalWeight += lot.WeightMg;
                        weightedPurity += (long)lot.SilverPurityBps * lot.WeightMg;
                    }
                }

                if (totalWeight > 0)
                {
                    purityBps = (int)(weightedPurity / totalWeight);
                    purityLabel = $"白银成色 {purityBps / 100.0:0.##}%";
                }
                else
                {
                    purityBps = defaultQingSilverBps;
                    purityLabel = $"库平纹银 {purityBps / 100.0:0.##}%";
                }
            }

            portStates[portId] = new PortViewStateDto(
                portId,
                displayName,
                purityBps,
                purityLabel,
                harborShips,
                nagasakiLockdown,
                ShowShinpaiQuota: isNagasaki);
        }

        return new WorldPresentationDto(season, monsoonLabel, isCrisis, portStates);
    }

    private List<CrisisBannerDto> BuildCrisisBanners()
    {
        var result = new List<CrisisBannerDto>();
        long tick = _world.Clock.Tick;
        var activeEvents = _world.HistoricalEvents.GetActiveEvents(tick, _calendar);
        
        foreach (var evt in activeEvents)
        {
            result.Add(new CrisisBannerDto(
                evt.Id,
                evt.Name,
                evt.Year,
                evt.Month,
                evt.DurationMonths,
                evt.Kind,
                evt.Severity,
                evt.AffectedPorts,
                evt.Notes));
        }
        
        return result;
    }

    private List<PricePointDto> BuildPrices()
    {
        var result = new List<PricePointDto>();
        var ship = _world.Ships[_playerShipId];
        var intel = _world.IntelFor(_playerHouseId);

        foreach (var portId in new[] { "ningbo_zhapu", "nagasaki", "manila", "canton_macau", "kyakhta", "ryukyu_annam" })
        {
            var node = _world.MarketFor(portId);
            bool present = ship.CurrentPortId == portId;

            if (present)
            {
                // Live price: the observer is physically at the port.
                result.Add(new PricePointDto(
                    portId, "copper_ingot", node.CopperMgPerWen,
                    _world.Clock.Tick, _world.Clock.Tick, true));
            }
            else
            {
                // Remote port: only the stale intel cache is visible (information fog).
                var entry = intel.TryGet(portId, "copper_ingot");
                if (entry is not null)
                {
                    result.Add(new PricePointDto(
                        portId, "copper_ingot", entry.QuotedPrice,
                        entry.ObservedTick, entry.DeliveredTick, false));
                }
                else
                {
                    result.Add(new PricePointDto(
                        portId, "copper_ingot", 0, 0, 0, false));
                }
            }
        }

        // Record a price history point for the chart (Ningbo live ruler).
        var ningboLive = result.FirstOrDefault(p => p.PortId == "ningbo_zhapu");
        if (ningboLive is not null)
        {
            _priceHistory.Add(ningboLive);
        }
        if (_priceHistory.Count > 2000)
        {
            _priceHistory.RemoveAt(0);
        }

        return result;
    }

    private List<LotDto> BuildLots()
    {
        var result = new List<LotDto>();
        foreach (var lot in _world.Lots.Values)
        {
            var loc = _world.Storage.GetLotLocation(lot.LotId);
            var def = _currencies.Get(lot.Currency);
            result.Add(new LotDto(
                lot.LotId, lot.Currency.Value, def.Name,
                lot.Weight.Milligrams, lot.SilverPurity.Bps, lot.CopperPurity.Bps,
                lot.NominalValue.Count, def.NominalUnit, loc.Id));
        }

        return result;
    }

    private List<GoodStackDto> BuildStacks()
    {
        var result = new List<GoodStackDto>();
        foreach (var stack in _world.Stacks.Values)
        {
            var loc = _world.Storage.GetStackLocation(stack.StackId);
            var def = _goods.Get(stack.Good);
            result.Add(new GoodStackDto(
                stack.StackId, stack.Good.Value, def.Name,
                stack.Quantity, stack.QualityBps, loc.Id));
        }

        return result;
    }

    private List<RouteDto> BuildRoutes()
    {
        var result = new List<RouteDto>();
        int month = _world.Clock.CurrentDate.Month;
        foreach (var route in _monsoon.All)
        {
            result.Add(new RouteDto(
                route.Id, route.From, route.To, route.TravelDays,
                route.RequiresShinpai, route.IsOpenInMonth(month)));
        }

        return result;
    }

    private List<ShipDto> BuildShips()
        {
            var result = new List<ShipDto>();
            foreach (var ship in _world.Ships.Values)
            {
                int occupiedSlots = ship.GetOccupiedSlots(_world.Storage);
                long currentMass = ship.GetCurrentCargoMassMg(_world.Storage, _world.Lots, _world.Stacks);
                result.Add(new ShipDto(
                    ship.ShipId, ship.Name, ship.CurrentPortId,
                    ship.IsSailing,
                    ship.CurrentEdge?.From,
                    ship.CurrentEdge?.To,
                    ship.DaysAtSea,
                    ship.CurrentEdge?.TravelDays ?? 0,
                    ship.GridSlots,
                    ship.MaxCargoMassMg,
                    occupiedSlots,
                    currentMass));
            }
    
            return result;
        }

    private long TotalSilverMg()
    {
        long total = 0;
        foreach (var lot in _world.Lots.Values)
        {
            total += lot.Weight.Milligrams * lot.SilverPurity.Bps / 10000;
        }

        return total;
    }

    private StorageLocation? ResolveLocation(string id)
    {
        var ship = _world.Ships[_playerShipId];
        if (id == ship.Hold.Id)
        {
            return ship.Hold;
        }

        var house = _world.Houses[_playerHouseId];
        if (id == house.HomeWarehouse.Id)
        {
            return house.HomeWarehouse;
        }

        if (id.StartsWith("wh_"))
        {
            return new StorageLocation(StorageKind.Warehouse, id);
        }

        return null;
    }

    // ---------------------------------------------------------------------
    // Currency / good id constants (mirror the gate test)
    // ---------------------------------------------------------------------

    private static readonly CurrencyId QingWenyin = new("qing_wenyin");
    private static readonly CurrencyId KeichoChogin = new("keicho_chogin");
    private static readonly CurrencyId Huangqian = new("qing_zhizhi_huangqian");
    private static readonly CurrencyId Qianlong = new("qianlong_qingqian");

    private static readonly GoodId RawSilk = new("raw_silk");
    private static readonly GoodId CopperIngot = new("copper_ingot");
    private static readonly GoodId Provisions = new("provisions");
}
