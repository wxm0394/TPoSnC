using System.Text.Json;
using SilverCopper.CoreSim.Data;

namespace SilverCopper.CoreSim.Navigation;

/// <summary>
/// A port definition loaded from <c>data/ports/ports.json</c>.
/// </summary>
public sealed class PortDefinition
{
    public string Id { get; }

    public string Name { get; }

    public string Country { get; }

    public bool RequiresShinpai { get; }

    public PortDefinition(string id, string name, string country, bool requiresShinpai)
    {
        Id = id;
        Name = name;
        Country = country;
        RequiresShinpai = requiresShinpai;
    }
}

/// <summary>
/// Loads the authoritative port table from <c>data/ports/ports.json</c>.
/// </summary>
public sealed class PortCatalog
{
    private readonly Dictionary<string, PortDefinition> _byId;

    public IReadOnlyCollection<PortDefinition> All => _byId.Values;

    private PortCatalog(Dictionary<string, PortDefinition> byId)
    {
        _byId = byId;
    }

    public static PortCatalog Load(string? path = null)
    {
        string file = path ?? DataPaths.PortsFile;
        string json = File.ReadAllText(file);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var byId = new Dictionary<string, PortDefinition>();
        foreach (var p in root.GetProperty("ports").EnumerateArray())
        {
            bool requiresShinpai = false;
            if (p.TryGetProperty("requiresShinpai", out var rs))
            {
                requiresShinpai = rs.GetBoolean();
            }

            var def = new PortDefinition(
                p.GetProperty("id").GetString()!,
                p.GetProperty("name").GetString()!,
                p.GetProperty("country").GetString()!,
                requiresShinpai);

            byId[def.Id] = def;
        }

        return new PortCatalog(byId);
    }

    public PortDefinition Get(string id)
    {
        if (!_byId.TryGetValue(id, out var def))
        {
            throw new KeyNotFoundException($"Unknown port: {id}.");
        }

        return def;
    }

    public bool TryGet(string id, out PortDefinition def) => _byId.TryGetValue(id, out def!);
}
