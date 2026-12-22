using System.Text.Json;
using SilverCopper.CoreSim.Data;

namespace SilverCopper.CoreSim.Metrology;

/// <summary>
/// Loads the authoritative mass unit table from <c>data/metrology/units.json</c>.
/// The atomic unit is the milligram; all conversions are integer multiples.
/// </summary>
public sealed class UnitCatalog
{
    private readonly Dictionary<string, UnitDefinition> _byId;

    public IReadOnlyCollection<UnitDefinition> All => _byId.Values;

    private UnitCatalog(Dictionary<string, UnitDefinition> byId)
    {
        _byId = byId;
    }

    public static UnitCatalog Load(string? path = null)
    {
        string file = path ?? DataPaths.UnitsFile;
        string json = File.ReadAllText(file);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var byId = new Dictionary<string, UnitDefinition>();
        foreach (var u in root.GetProperty("units").EnumerateArray())
        {
            var def = new UnitDefinition(
                u.GetProperty("id").GetString()!,
                u.GetProperty("name").GetString()!,
                u.GetProperty("milligrams").GetInt64());

            byId[def.Id] = def;
        }

        return new UnitCatalog(byId);
    }

    public UnitDefinition Get(string id)
    {
        if (!_byId.TryGetValue(id, out var def))
        {
            throw new KeyNotFoundException($"Unknown unit: {id}.");
        }

        return def;
    }

    public bool TryGet(string id, out UnitDefinition def) => _byId.TryGetValue(id, out def!);
}
