using System.Text.Json;
using SilverCopper.CoreSim.Data;

namespace SilverCopper.CoreSim.Recipes;

/// <summary>
/// An upkeep recipe for ships in port or at sea. Loaded from
/// <c>data/recipes/upkeep.json</c>.
/// </summary>
public sealed class UpkeepRecipe
{
    public string Id { get; }

    public string Name { get; }

    public string Kind { get; }

    public int ProvisionsPerDay { get; }

    public long SilverFeePerDayMg { get; }

    public UpkeepRecipe(
        string id,
        string name,
        string kind,
        int provisionsPerDay,
        long silverFeePerDayMg)
    {
        Id = id;
        Name = name;
        Kind = kind;
        ProvisionsPerDay = provisionsPerDay;
        SilverFeePerDayMg = silverFeePerDayMg;
    }
}

/// <summary>
/// Loads upkeep recipes from <c>data/recipes/upkeep.json</c>.
/// </summary>
public sealed class UpkeepCatalog
{
    private readonly Dictionary<string, UpkeepRecipe> _byId;

    public IReadOnlyCollection<UpkeepRecipe> All => _byId.Values;

    private UpkeepCatalog(Dictionary<string, UpkeepRecipe> byId)
    {
        _byId = byId;
    }

    public static UpkeepCatalog Load(string? path = null)
    {
        string file = path ?? DataPaths.UpkeepFile;
        string json = File.ReadAllText(file);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var byId = new Dictionary<string, UpkeepRecipe>();
        foreach (var r in root.GetProperty("recipes").EnumerateArray())
        {
            var def = new UpkeepRecipe(
                r.GetProperty("id").GetString()!,
                r.GetProperty("name").GetString()!,
                r.GetProperty("kind").GetString()!,
                r.GetProperty("provisionsPerDay").GetInt32(),
                r.GetProperty("silverFeePerDayMg").GetInt64());

            byId[def.Id] = def;
        }

        return new UpkeepCatalog(byId);
    }

    public UpkeepRecipe Get(string id)
    {
        if (!_byId.TryGetValue(id, out var def))
        {
            throw new KeyNotFoundException($"Unknown upkeep recipe: {id}.");
        }

        return def;
    }

    public bool TryGet(string id, out UpkeepRecipe def) => _byId.TryGetValue(id, out def!);
}
