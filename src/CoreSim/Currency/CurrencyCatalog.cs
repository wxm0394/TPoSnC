using System.Text.Json;
using SilverCopper.CoreSim.Data;

namespace SilverCopper.CoreSim.Currency;

/// <summary>
/// Loads the authoritative currency definitions from
/// <c>data/currencies/currencies.json</c>.
/// </summary>
public sealed class CurrencyCatalog
{
    private readonly Dictionary<CurrencyId, CurrencyDefinition> _byId;

    public IReadOnlyCollection<CurrencyDefinition> All => _byId.Values;

    private CurrencyCatalog(Dictionary<CurrencyId, CurrencyDefinition> byId)
    {
        _byId = byId;
    }

    public static CurrencyCatalog Load(string? path = null)
    {
        string file = path ?? DataPaths.CurrenciesFile;
        string json = File.ReadAllText(file);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var byId = new Dictionary<CurrencyId, CurrencyDefinition>();
        foreach (var c in root.GetProperty("currencies").EnumerateArray())
        {
            var def = new CurrencyDefinition(
                new CurrencyId(c.GetProperty("id").GetString()!),
                c.GetProperty("name").GetString()!,
                c.GetProperty("kind").GetString()!,
                c.GetProperty("nominalUnit").GetString()!,
                c.GetProperty("nominalUnitMg").GetInt64(),
                new PurityBps(c.GetProperty("defaultSilverPurityBps").GetInt32()),
                new PurityBps(c.GetProperty("defaultCopperPurityBps").GetInt32()),
                c.GetProperty("privateMeltWedgeBps").GetInt32(),
                c.GetProperty("meltFireLossBps").GetInt32(),
                c.GetProperty("privateMintWedgeBps").GetInt32(),
                c.GetProperty("mintFireLossBps").GetInt32(),
                c.GetProperty("mintCoinWeightMg").GetInt64(),
                c.GetProperty("tinBps").GetInt32());

            byId[def.Id] = def;
        }

        return new CurrencyCatalog(byId);
    }

    public CurrencyDefinition Get(CurrencyId id)
    {
        if (!_byId.TryGetValue(id, out var def))
        {
            throw new KeyNotFoundException($"Unknown currency: {id}.");
        }

        return def;
    }

    public bool TryGet(CurrencyId id, out CurrencyDefinition def) => _byId.TryGetValue(id, out def!);
}
