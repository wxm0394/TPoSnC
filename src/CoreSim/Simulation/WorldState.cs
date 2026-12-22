using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Campaign;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Intel;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Markets;
using SilverCopper.CoreSim.Navigation;
using SilverCopper.CoreSim.Policy;
using SilverCopper.CoreSim.Recipes;
using SilverCopper.CoreSim.Data;

namespace SilverCopper.CoreSim.Simulation;

/// <summary>
/// The single mutable authority of the world. Godot node fields, plugin
/// inventories, chart series, and dialogue variables are all caches.
/// </summary>
public sealed class WorldState
{
    public LunarClock Clock { get; }

    public WorldIdAllocator Ids { get; }

    public StorageRegistry Storage { get; } = new();

    public PolicyEngine Policy { get; } = new();

    public MonsoonGraph Monsoon { get; }

    public CommandQueue Commands { get; } = new();

    public Dictionary<long, TradingHouse> Houses { get; } = new();

    public Dictionary<long, Ship> Ships { get; } = new();

    public Dictionary<long, CaravanAgent> Caravans { get; } = new();

    public Dictionary<long, CurrencyLot> Lots { get; } = new();

    public Dictionary<long, GoodStack> Stacks { get; } = new();

    public Dictionary<string, MarketIntelCache> HouseIntel { get; } = new();

    /// <summary>
    /// One market node per port. The live order book is readable only by agents
    /// physically present at the port.
    /// </summary>
    public Dictionary<string, MarketNode> Markets { get; } = new();

    /// <summary>
    /// Metal-conservation audit ledger for private melt/mint (ARCHITECTURE.md §4.4).
    /// </summary>
    public MetalAuditLedger MetalAudit { get; } = new();

    /// <summary>
    /// Production catalog with runtime state for deterministic save/load.
    /// </summary>
    public ProductionCatalog Production { get; }

    /// <summary>
    /// Historical event catalog for policy-driven economic crises.
    /// </summary>
    public HistoricalEventCatalog HistoricalEvents { get; }

    /// <summary>
    /// Mutable policy state that historical events can modify.
    /// </summary>
    public PolicyState PolicyState { get; } = new();

    /// <summary>
    /// Campaign system: player identity, annual copper quota, and reputation.
    /// </summary>
    public PlayerIdentity? PlayerIdentity { get; set; }
    public AnnualCopperQuota? CurrentQuota { get; set; }
    public FourClassReputation Reputation { get; } = new();

    /// <summary>
    /// Wealth Ideology Scale (财观念刻度): -1000 (厚商利农) to +1000 (重农抑商).
    /// </summary>
    public WealthIdeologyScale WealthIdeology { get; } = new();

    /// <summary>
    /// Memorial catalog for submitting 经世策论.
    /// </summary>
    public MemorialCatalog MemorialCatalog { get; }

    public WorldState(LunarClock clock, MonsoonGraph monsoon, ProductionCatalog? production = null, HistoricalEventCatalog? historicalEvents = null, MemorialCatalog? memorialCatalog = null)
    {
        Clock = clock;
        Monsoon = monsoon;
        Ids = new WorldIdAllocator();
        Production = production ?? ProductionCatalog.Load();
        HistoricalEvents = historicalEvents ?? HistoricalEventCatalog.Load();
        MemorialCatalog = memorialCatalog ?? MemorialCatalog.Load();
    }

    public MarketNode MarketFor(string portId)
    {
        if (!Markets.TryGetValue(portId, out var node))
        {
            node = new MarketNode(portId);
            Markets[portId] = node;
        }

        return node;
    }

    public MarketIntelCache IntelFor(long houseId)
    {
        if (!HouseIntel.TryGetValue(houseId.ToString(), out var cache))
        {
            cache = new MarketIntelCache();
            HouseIntel[houseId.ToString()] = cache;
        }

        return cache;
    }

    /// <summary>
    /// Audits the total copper mass in the world (ARCHITECTURE.md §4.4).
    /// Sum of pure copper in all copper-currency lots + pure copper in all
    /// copper_ingot GoodStacks + accumulated losses in MetalAuditLedger.
    /// This is the "current live + losses" term of the conservation identity.
    /// </summary>
    public long AuditTotalCopperMg()
    {
        long total = 0;

        // Pure copper in copper-currency lots
        foreach (var lot in Lots.Values)
        {
            if (lot.Currency.Value.StartsWith("qing_zhizhi") ||
                lot.Currency.Value.StartsWith("qianlong") ||
                lot.Currency.Value.StartsWith("private_small") ||
                lot.Currency.Value.StartsWith("kan_ei"))
            {
                total += lot.Weight.Milligrams * lot.CopperPurity.Bps / 10000;
            }
        }

        // Pure copper in copper_ingot GoodStacks
        foreach (var stack in Stacks.Values)
        {
            if (stack.Good.Value == "copper_ingot")
            {
                total += stack.Quantity * stack.QualityBps / 10000;
            }
        }

        // Accumulated losses
        total += MetalAudit.TotalLossMg;

        return total;
    }

    /// <summary>
    /// Audits the total silver mass in the world (pure silver in all silver lots).
    /// This is the "current live" term of the silver conservation identity.
    /// </summary>
    public long AuditTotalSilverMg()
    {
        long total = 0;
        foreach (var lot in Lots.Values)
        {
            total += lot.Weight.Milligrams * lot.SilverPurity.Bps / 10000;
        }
        return total;
    }

    /// <summary>
    /// Copper conservation error (mg) under the Iteration 2A identity:
    ///   初始总金属 + 累计外生注入 == 当前全宇宙流通与库存金属 + 累计火耗 + 累计消费/窖藏汇
    /// i.e.  initial + inflow == current + losses + sinks.
    /// Returns 0 when conservation holds exactly.
    /// </summary>
    public long AuditCopperErrorMg(long initialCopperMg)
    {
        long left = initialCopperMg + MetalAudit.ExogenousCopperInflowMg;
        long right = AuditTotalCopperMg() + MetalAudit.CopperConsumptionSinkMg;
        return left - right;
    }

    /// <summary>
    /// Silver conservation error (mg) under the Iteration 2A identity:
    ///   initial + inflow == current + hoarding sink.
    /// Returns 0 when conservation holds exactly.
    /// </summary>
    public long AuditSilverErrorMg(long initialSilverMg)
    {
        long left = initialSilverMg + MetalAudit.ExogenousSilverInflowMg;
        long right = AuditTotalSilverMg() + MetalAudit.SilverHoardingSinkMg;
        return left - right;
    }
}
