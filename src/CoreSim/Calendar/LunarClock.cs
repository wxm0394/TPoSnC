namespace SilverCopper.CoreSim.Calendar;

/// <summary>
/// A deterministic lunisolar clock. <see cref="Tick"/> is a monotonic day ordinal
/// (long) from the epoch. The clock advances one day at a time and reports the
/// current <see cref="LunarDate"/>. No wall-clock time is used.
/// </summary>
public sealed class LunarClock
{
    private readonly LunarCalendar _calendar;
    private readonly List<LunarMonth> _orderedMonths;
    private readonly List<int> _monthStartTick; // tick of day 1 of each month

    public long Tick { get; private set; }

    public LunarDate CurrentDate { get; private set; }

    /// <summary>
    /// The underlying lunar calendar.
    /// </summary>
    public LunarCalendar Calendar => _calendar;

    public LunarClock(LunarCalendar calendar, int startYear = 1645)
    {
        _calendar = calendar;
        _orderedMonths = new List<LunarMonth>();
        _monthStartTick = new List<int>();

        int tick = 0;
        for (int year = calendar.FirstYear; year <= calendar.LastYear; year++)
        {
            foreach (var month in calendar.MonthsOfYear(year))
            {
                _monthStartTick.Add(tick);
                _orderedMonths.Add(month);
                tick += month.Days;
            }
        }

        // Find the start month for the requested year.
        int startIndex = 0;
        for (int i = 0; i < _orderedMonths.Count; i++)
        {
            if (_orderedMonths[i].Year == startYear && !_orderedMonths[i].IsLeap && _orderedMonths[i].Month == 1)
            {
                startIndex = i;
                break;
            }
        }

        Tick = _monthStartTick[startIndex];
        CurrentDate = new LunarDate(
            _orderedMonths[startIndex].Year,
            _orderedMonths[startIndex].Month,
            _orderedMonths[startIndex].IsLeap,
            1);
    }

    public void AdvanceOneDay()
    {
        Tick++;
        int monthIndex = FindMonthIndex(Tick);
        var month = _orderedMonths[monthIndex];
        int day = (int)(Tick - _monthStartTick[monthIndex]) + 1;
        CurrentDate = new LunarDate(month.Year, month.Month, month.IsLeap, day);
    }

    /// <summary>
    /// Converts a monotonic day tick to its corresponding <see cref="LunarDate"/>
    /// in O(log M) time using binary search over the pre-computed month-start ticks.
    /// This avoids the O(N) day-by-day stepping that would otherwise be required to
    /// reach an arbitrary tick from the epoch.
    /// </summary>
    public static LunarDate DateAtTick(LunarCalendar calendar, long tick)
    {
        var clock = new LunarClock(calendar, calendar.FirstYear);
        return clock.DateAtTickInternal(tick);
    }

    /// <summary>
    /// Instance variant of <see cref="DateAtTick"/> that reuses this clock's
    /// pre-computed month tables for O(log M) lookup.
    /// </summary>
    public LunarDate DateAtTickInternal(long tick)
    {
        int monthIndex = FindMonthIndex(tick);
        var month = _orderedMonths[monthIndex];
        int day = (int)(tick - _monthStartTick[monthIndex]) + 1;
        return new LunarDate(month.Year, month.Month, month.IsLeap, day);
    }

    private int FindMonthIndex(long tick)
    {
        // Binary search for the last month whose start tick <= tick.
        int lo = 0;
        int hi = _orderedMonths.Count - 1;
        int result = 0;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (_monthStartTick[mid] <= tick)
            {
                result = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return result;
    }
}
