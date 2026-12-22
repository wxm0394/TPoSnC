using System.Collections.Generic;
using System.Text.Json;
using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Data;

namespace SilverCopper.CoreSim.Policy;

/// <summary>
/// A historical event that modifies production recipe parameters AND policy state
/// during its active period. Events are loaded from data/policy/historical_events.json
/// and applied by the PolicyEngine.
/// </summary>
public sealed class HistoricalEvent
{
    public string Id { get; }
    public string Name { get; }
    public int Year { get; }
    public int Month { get; }
    public int DurationMonths { get; }
    public string Kind { get; }
    public double Severity { get; }
    public IReadOnlyList<string> AffectedPorts { get; }
    public double CopperInflowMultiplier { get; }
    public double SilverInflowMultiplier { get; }
    public double CopperConsumptionMultiplier { get; }
    public double SilverHoardingMultiplier { get; }
    public string Notes { get; }
    public IReadOnlyList<PolicyMutation> PolicyMutations { get; }

    // Cached tick boundaries for O(1) IsActiveAt checks.
    // Computed lazily on first call to IsActiveAt.
    private long? _startTick;
    private long? _endTick;

    public HistoricalEvent(
        string id,
        string name,
        int year,
        int month,
        int durationMonths,
        string kind,
        double severity,
        IReadOnlyList<string> affectedPorts,
        double copperInflowMultiplier,
        double silverInflowMultiplier,
        double copperConsumptionMultiplier,
        double silverHoardingMultiplier,
        string notes,
        IReadOnlyList<PolicyMutation>? policyMutations = null)
    {
        Id = id;
        Name = name;
        Year = year;
        Month = month;
        DurationMonths = durationMonths;
        Kind = kind;
        Severity = severity;
        AffectedPorts = affectedPorts;
        CopperInflowMultiplier = copperInflowMultiplier;
        SilverInflowMultiplier = silverInflowMultiplier;
        CopperConsumptionMultiplier = copperConsumptionMultiplier;
        SilverHoardingMultiplier = silverHoardingMultiplier;
        Notes = notes;
        PolicyMutations = policyMutations ?? new List<PolicyMutation>();
    }

    /// <summary>
    /// Returns true if this event is active at the given tick.
    /// Uses cached tick boundaries for O(1) check after first call.
    /// </summary>
    public bool IsActiveAt(long tick, LunarCalendar calendar)
    {
        // Lazy initialization of tick boundaries
        if (!_startTick.HasValue || !_endTick.HasValue)
        {
            long st = calendar.TickAt(Year, Month);
            int endYear = Year + (Month + DurationMonths - 1) / 12;
            int endMonth = (Month + DurationMonths - 1) % 12 + 1;
            long et = calendar.TickAt(endYear, endMonth);
            // TickAt returns the start of the month; we need the end of the end month.
            // Get the start of the next month and subtract 1.
            int nextYear = endYear;
            int nextMonth = endMonth + 1;
            if (nextMonth > 12)
            {
                nextMonth = 1;
                nextYear++;
            }
            long nextMonthStart = calendar.TickAt(nextYear, nextMonth);
            if (nextMonthStart >= 0)
            {
                et = nextMonthStart - 1;
            }
            else
            {
                // Fallback: use the last day of the calendar
                et = calendar.TotalDays - 1;
            }

            _startTick = st;
            _endTick = et;
        }

        return tick >= _startTick.Value && tick <= _endTick.Value;
    }
}

/// <summary>
/// Catalog of historical events loaded from JSON.
/// </summary>
public sealed class HistoricalEventCatalog
{
    private readonly List<HistoricalEvent> _events = new();

    public IReadOnlyList<HistoricalEvent> All => _events;

    public static HistoricalEventCatalog Load(string? path = null)
    {
        string file = path ?? DataPaths.HistoricalEventsFile;
        string json = File.ReadAllText(file);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var catalog = new HistoricalEventCatalog();
        foreach (var e in root.GetProperty("events").EnumerateArray())
        {
            var affectedPorts = new List<string>();
            foreach (var p in e.GetProperty("affectedPorts").EnumerateArray())
            {
                affectedPorts.Add(p.GetString()!);
            }

            // Parse policyMutations if present
            var policyMutations = new List<PolicyMutation>();
            if (e.TryGetProperty("policyMutations", out var mutationsElement))
            {
                foreach (var m in mutationsElement.EnumerateArray())
                {
                    var targetProperty = m.GetProperty("targetProperty").GetString()!;
                    var operation = m.GetProperty("operation").GetString()!;
                    var valueElement = m.GetProperty("value");
                    object value = valueElement.ValueKind switch
                    {
                        JsonValueKind.Number => valueElement.GetInt64(),
                        JsonValueKind.True => true,
                        JsonValueKind.False => false,
                        JsonValueKind.String => valueElement.GetString()!,
                        _ => valueElement.GetInt64()
                    };
                    policyMutations.Add(new PolicyMutation(targetProperty, operation, value));
                }
            }

            var evt = new HistoricalEvent(
                e.GetProperty("id").GetString()!,
                e.GetProperty("name").GetString()!,
                e.GetProperty("year").GetInt32(),
                e.GetProperty("month").GetInt32(),
                e.GetProperty("durationMonths").GetInt32(),
                e.GetProperty("kind").GetString()!,
                e.GetProperty("severity").GetDouble(),
                affectedPorts,
                e.GetProperty("copperInflowMultiplier").GetDouble(),
                e.GetProperty("silverInflowMultiplier").GetDouble(),
                e.GetProperty("copperConsumptionMultiplier").GetDouble(),
                e.GetProperty("silverHoardingMultiplier").GetDouble(),
                e.GetProperty("notes").GetString()!,
                policyMutations);

            catalog._events.Add(evt);
        }

        return catalog;
    }

    /// <summary>
    /// Gets all events active at the given tick.
    /// </summary>
    public IReadOnlyList<HistoricalEvent> GetActiveEvents(long tick, LunarCalendar calendar)
    {
        var active = new List<HistoricalEvent>();
        foreach (var evt in _events)
        {
            if (evt.IsActiveAt(tick, calendar))
            {
                active.Add(evt);
            }
        }
        return active;
    }

    /// <summary>
    /// Computes the combined multiplier for a given recipe kind and port at the given tick.
    /// Iterates events directly without allocating an intermediate list.
    /// </summary>
    public double GetMultiplier(string recipeKind, string portId, long tick, LunarCalendar calendar)
    {
        double multiplier = 1.0;
        foreach (var evt in _events)
        {
            if (!evt.IsActiveAt(tick, calendar)) continue;
            if (!evt.AffectedPorts.Contains(portId)) continue;

            switch (recipeKind)
            {
                case "exogenous_copper_inflow":
                    multiplier *= evt.CopperInflowMultiplier;
                    break;
                case "exogenous_silver_inflow":
                    multiplier *= evt.SilverInflowMultiplier;
                    break;
                case "copper_consumption_sink":
                    multiplier *= evt.CopperConsumptionMultiplier;
                    break;
                case "silver_hoarding_sink":
                    multiplier *= evt.SilverHoardingMultiplier;
                    break;
            }
        }
        return multiplier;
    }
}
