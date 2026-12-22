namespace SilverCopper.CoreSim.Navigation;

/// <summary>
/// A directed monsoon route between two ports. Open months are lunar months.
/// A→B being open does not imply B→A is open.
/// </summary>
public sealed class MonsoonRoute
{
    public string Id { get; }

    public string From { get; }

    public string To { get; }

    public IReadOnlySet<int> OpenMonths { get; }

    public int TravelDays { get; }

    public bool RequiresShinpai { get; }

    public MonsoonRoute(
        string id,
        string from,
        string to,
        IReadOnlySet<int> openMonths,
        int travelDays,
        bool requiresShinpai)
    {
        Id = id;
        From = from;
        To = to;
        OpenMonths = openMonths;
        TravelDays = travelDays;
        RequiresShinpai = requiresShinpai;
    }

    public bool IsOpenInMonth(int lunarMonth) => OpenMonths.Contains(lunarMonth);

    public override string ToString() => $"{From}->{To} ({string.Join(",", OpenMonths)})";
}
