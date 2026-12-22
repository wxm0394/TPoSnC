using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using SilverCopper.CoreSim.Data;

namespace SilverCopper.CoreSim.Recipes;

/// <summary>
/// A production/consumption recipe for exogenous sources and sinks.
/// Loaded from <c>data/recipes/production.json</c>.
/// </summary>
public sealed class ProductionRecipe
{
    public string Id { get; }
    public string Name { get; }
    public string Kind { get; }
    public string PortId { get; }
    public int PeriodDays { get; }
    public long CopperInflowMg { get; }
    public long SilverInflowMg { get; }
    public long CopperSinkMg { get; }
    public long SilverSinkMg { get; }

    // Runtime state: next tick this recipe should execute.
    // Used for deterministic save/load - recipes run on the same ABSOLUTE schedule
    // (tick % PeriodDays == 0) regardless of when the world was loaded.
    // Initialized to 0 so the first run occurs at tick 0.
    public long NextRunTick { get; set; } = 0;

    public ProductionRecipe(
        string id,
        string name,
        string kind,
        string portId,
        int periodDays,
        long copperInflowMg,
        long silverInflowMg,
        long copperSinkMg,
        long silverSinkMg)
    {
        Id = id;
        Name = name;
        Kind = kind;
        PortId = portId;
        PeriodDays = periodDays;
        CopperInflowMg = copperInflowMg;
        SilverInflowMg = silverInflowMg;
        CopperSinkMg = copperSinkMg;
        SilverSinkMg = silverSinkMg;
    }
}

/// <summary>
/// Loads production recipes from <c>data/recipes/production.json</c>.
/// </summary>
public sealed class ProductionCatalog
{
    private readonly Dictionary<string, ProductionRecipe> _byId;
    private readonly List<ProductionRecipe> _allSorted;

    public IReadOnlyCollection<ProductionRecipe> All => _allSorted;

    /// <summary>
    /// Creates an empty production catalog for testing.
    /// </summary>
    public ProductionCatalog()
    {
        _byId = new Dictionary<string, ProductionRecipe>();
        _allSorted = new List<ProductionRecipe>();
    }

    private ProductionCatalog(Dictionary<string, ProductionRecipe> byId)
    {
        _byId = byId;
        _allSorted = byId.Values.OrderBy(r => r.Id).ToList();
    }

    public static ProductionCatalog Load(string? path = null)
    {
        string file = path ?? DataPaths.ProductionFile;
        string json = File.ReadAllText(file);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var byId = new Dictionary<string, ProductionRecipe>();
        foreach (var r in root.GetProperty("recipes").EnumerateArray())
        {
            var def = new ProductionRecipe(
                r.GetProperty("id").GetString()!,
                r.GetProperty("name").GetString()!,
                r.GetProperty("kind").GetString()!,
                r.GetProperty("portId").GetString()!,
                r.GetProperty("periodDays").GetInt32(),
                r.TryGetProperty("copperInflowMg", out var ci) ? ci.GetInt64() : 0,
                r.TryGetProperty("silverInflowMg", out var si) ? si.GetInt64() : 0,
                r.TryGetProperty("copperSinkMg", out var cs) ? cs.GetInt64() : 0,
                r.TryGetProperty("silverSinkMg", out var ss) ? ss.GetInt64() : 0);

            byId[def.Id] = def;
        }

        return new ProductionCatalog(byId);
    }

    public ProductionRecipe Get(string id)
    {
        if (!_byId.TryGetValue(id, out var def))
        {
            throw new KeyNotFoundException($"Unknown production recipe: {id}.");
        }

        return def;
    }

    public bool TryGet(string id, out ProductionRecipe def) => _byId.TryGetValue(id, out def!);

    /// <summary>
    /// Serializes the runtime state (next run ticks) for deterministic save/load.
    /// </summary>
    public Dictionary<string, long> GetRuntimeState()
    {
        return _byId.ToDictionary(kv => kv.Key, kv => kv.Value.NextRunTick);
    }

    /// <summary>
    /// Restores the runtime state (next run ticks) after deserialization.
    /// </summary>
    public void RestoreRuntimeState(Dictionary<string, long> state)
    {
        foreach (var kv in state)
        {
            if (_byId.TryGetValue(kv.Key, out var recipe))
            {
                recipe.NextRunTick = kv.Value;
            }
        }
    }
}
