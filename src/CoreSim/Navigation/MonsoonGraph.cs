using System.Text.Json;
using SilverCopper.CoreSim.Data;

namespace SilverCopper.CoreSim.Navigation;

/// <summary>
/// The directed graph of monsoon routes. A route is open only in its configured
/// lunar months. A ship that has already departed completes its current edge;
/// the monsoon lock only rejects departures that have not yet left.
/// </summary>
public sealed class MonsoonGraph
{
    private readonly Dictionary<string, MonsoonRoute> _byId = new();
    private readonly Dictionary<(string From, string To), MonsoonRoute> _byEndpoints = new();

    public IReadOnlyCollection<MonsoonRoute> All => _byId.Values;

    public static MonsoonGraph Load(string? path = null)
    {
        string file = path ?? DataPaths.RoutesFile;
        string json = File.ReadAllText(file);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var graph = new MonsoonGraph();
        foreach (var r in root.GetProperty("routes").EnumerateArray())
        {
            var openMonths = new HashSet<int>();
            foreach (var m in r.GetProperty("openMonths").EnumerateArray())
            {
                openMonths.Add(m.GetInt32());
            }

            bool requiresShinpai = false;
            if (r.TryGetProperty("requiresShinpai", out var rs))
            {
                requiresShinpai = rs.GetBoolean();
            }

            var route = new MonsoonRoute(
                r.GetProperty("id").GetString()!,
                r.GetProperty("from").GetString()!,
                r.GetProperty("to").GetString()!,
                openMonths,
                r.GetProperty("travelDays").GetInt32(),
                requiresShinpai);

            graph._byId[route.Id] = route;
            graph._byEndpoints[(route.From, route.To)] = route;
        }

        return graph;
    }

    public MonsoonRoute Get(string id)
    {
        if (!_byId.TryGetValue(id, out var route))
        {
            throw new KeyNotFoundException($"Unknown route: {id}.");
        }

        return route;
    }

    public bool TryGet(string from, string to, out MonsoonRoute route) =>
        _byEndpoints.TryGetValue((from, to), out route!);

    /// <summary>
    /// Returns true if a ship may depart from <paramref name="from"/> to
    /// <paramref name="to"/> in the given lunar month.
    /// </summary>
    public bool CanDepart(string from, string to, int lunarMonth)
    {
        if (!_byEndpoints.TryGetValue((from, to), out var route))
        {
            return false;
        }

        return route.IsOpenInMonth(lunarMonth);
    }
}
