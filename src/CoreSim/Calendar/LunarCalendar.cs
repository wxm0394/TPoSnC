using System.Text.Json;
using SilverCopper.CoreSim.Data;

namespace SilverCopper.CoreSim.Calendar;

/// <summary>
/// Loads the authoritative lunar month table from
/// <c>data/calendar/lunar-months.json</c> and provides lookups by year.
/// The runtime clock only reads this integer table; no astronomical floats
/// are used at runtime.
/// </summary>
public sealed class LunarCalendar
{
    private readonly Dictionary<int, List<LunarMonth>> _byYear;

    // Lazily-built flat month table for O(log M) tick-to-date lookup.
    private List<LunarMonth>? _orderedMonths;
    private List<int>? _monthStartTick;

    public int FirstYear { get; }

    public int LastYear { get; }

    public int TotalDays { get; }

    private LunarCalendar(
        Dictionary<int, List<LunarMonth>> byYear,
        int firstYear,
        int lastYear,
        int totalDays)
    {
        _byYear = byYear;
        FirstYear = firstYear;
        LastYear = lastYear;
        TotalDays = totalDays;
    }

    /// <summary>
    /// Builds (once) a flat, chronologically ordered month table with the
    /// day-1 tick of each month, enabling O(log M) tick-to-date conversion.
    /// </summary>
    private void EnsureMonthTable()
    {
        if (_orderedMonths != null) return;

        var months = new List<LunarMonth>();
        var startTicks = new List<int>();
        int tick = 0;
        for (int year = FirstYear; year <= LastYear; year++)
        {
            foreach (var month in MonthsOfYear(year))
            {
                startTicks.Add(tick);
                months.Add(month);
                tick += month.Days;
            }
        }

        _orderedMonths = months;
        _monthStartTick = startTicks;
    }

    /// <summary>
    /// Converts a monotonic day tick to its corresponding <see cref="LunarDate"/>
    /// in O(log M) time using binary search over the cached month-start ticks.
    /// </summary>
    public LunarDate DateAtTick(long tick)
    {
        EnsureMonthTable();
        int lo = 0;
        int hi = _orderedMonths!.Count - 1;
        int result = 0;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (_monthStartTick![mid] <= tick)
            {
                result = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        var month = _orderedMonths[result];
        int day = (int)(tick - _monthStartTick![result]) + 1;
        return new LunarDate(month.Year, month.Month, month.IsLeap, day);
    }

    /// <summary>
    /// Returns the tick of day 1 of the given (year, month) in O(log M) time
    /// using the cached month-start-tick table. Returns -1 if the month does
    /// not exist in the calendar (e.g. a non-leap month that is absent).
    /// </summary>
    public long TickAt(int year, int month)
    {
        EnsureMonthTable();
        int lo = 0;
        int hi = _orderedMonths!.Count - 1;
        int result = -1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            var m = _orderedMonths[mid];
            if (m.Year < year || (m.Year == year && m.Month < month))
            {
                result = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        // result is the last month strictly before (year, month); the next
        // month must be exactly (year, month) for it to exist.
        int candidate = result + 1;
        if (candidate < _orderedMonths.Count)
        {
            var m = _orderedMonths[candidate];
            if (m.Year == year && m.Month == month)
            {
                return _monthStartTick![candidate];
            }
        }

        return -1;
    }

    public static LunarCalendar Load(string? path = null)
    {
        string file = path ?? DataPaths.LunarMonthsFile;
        string json = File.ReadAllText(file);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var byYear = new Dictionary<int, List<LunarMonth>>();
        int firstYear = int.MaxValue;
        int lastYear = int.MinValue;
        int totalDays = 0;

        foreach (var m in root.GetProperty("months").EnumerateArray())
        {
            int year = m.GetProperty("year").GetInt32();
            int month = m.GetProperty("month").GetInt32();
            bool leap = m.GetProperty("leap").GetBoolean();
            int days = m.GetProperty("days").GetInt32();

            if (year < firstYear) firstYear = year;
            if (year > lastYear) lastYear = year;
            totalDays += days;

            if (!byYear.TryGetValue(year, out var list))
            {
                list = new List<LunarMonth>();
                byYear[year] = list;
            }

            list.Add(new LunarMonth(year, month, leap, days));
        }

        if (byYear.Count == 0)
        {
            throw new InvalidDataException("Lunar calendar contains no months.");
        }

        return new LunarCalendar(byYear, firstYear, lastYear, totalDays);
    }

    public IReadOnlyList<LunarMonth> MonthsOfYear(int year)
    {
        if (!_byYear.TryGetValue(year, out var list))
        {
            throw new ArgumentOutOfRangeException(nameof(year), $"No lunar data for year {year}.");
        }

        return list;
    }

    public int DaysInYear(int year) => MonthsOfYear(year).Sum(m => m.Days);

    public bool IsLeapMonth(int year, int month)
    {
        foreach (var m in MonthsOfYear(year))
        {
            if (m.Month == month && m.IsLeap)
            {
                return true;
            }
        }

        return false;
    }
}
