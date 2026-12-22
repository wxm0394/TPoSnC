using System.Text.Json;
using SilverCopper.CoreSim.Data;
using SilverCopper.CoreSim.Logistics;

namespace SilverCopper.CoreSim.Data;

/// <summary>
/// A good definition loaded from <c>data/goods/goods.json</c>.
/// </summary>
public sealed class GoodDefinition
{
    public string Id { get; }

    public string Name { get; }

    public string Category { get; }

    public string Notes { get; }

    public GoodDefinition(string id, string name, string category, string notes)
    {
        Id = id;
        Name = name;
        Category = category;
        Notes = notes;
    }
}

/// <summary>
/// Loads the authoritative good table from <c>data/goods/goods.json</c>.
/// </summary>
public sealed class GoodCatalog
{
    private readonly Dictionary<string, GoodDefinition> _byId;

    public IReadOnlyCollection<GoodDefinition> All => _byId.Values;

    private GoodCatalog(Dictionary<string, GoodDefinition> byId)
    {
        _byId = byId;
    }

    public static GoodCatalog Load(string? path = null)
    {
        string file = path ?? DataPaths.GoodsFile;
        string json = File.ReadAllText(file);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var byId = new Dictionary<string, GoodDefinition>();
        foreach (var g in root.GetProperty("goods").EnumerateArray())
        {
            var def = new GoodDefinition(
                g.GetProperty("id").GetString()!,
                g.GetProperty("name").GetString()!,
                g.GetProperty("category").GetString()!,
                g.GetProperty("notes").GetString()!);

            byId[def.Id] = def;
        }

        return new GoodCatalog(byId);
    }

    public GoodDefinition Get(string id)
    {
        if (!_byId.TryGetValue(id, out var def))
        {
            throw new KeyNotFoundException($"Unknown good: {id}.");
        }

        return def;
    }

    public bool TryGet(string id, out GoodDefinition def) => _byId.TryGetValue(id, out def!);
}
