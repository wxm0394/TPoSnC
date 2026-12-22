namespace SilverCopper.CoreSim.Data;

/// <summary>
/// Resolves the authoritative <c>data/</c> directory at the repository root.
/// CoreSim loads economic data directly from these files; Godot .tres/.tscn
/// resources are never the sole source of market, monsoon, or currency data.
/// </summary>
public static class DataPaths
{
    /// <summary>
    /// The repository root is the directory that contains <c>data/</c>.
    /// We walk up from the current working directory until we find it.
    /// </summary>
    public static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "data")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException(
            "Could not locate the repository root (a directory containing 'data/').");
    }

    public static string DataDirectory => Path.Combine(FindRepositoryRoot(), "data");

    public static string CalendarDirectory => Path.Combine(DataDirectory, "calendar");

    public static string LunarMonthsFile => Path.Combine(CalendarDirectory, "lunar-months.json");

    public static string MetrologyDirectory => Path.Combine(DataDirectory, "metrology");

    public static string UnitsFile => Path.Combine(MetrologyDirectory, "units.json");

    public static string CurrenciesDirectory => Path.Combine(DataDirectory, "currencies");

    public static string CurrenciesFile => Path.Combine(CurrenciesDirectory, "currencies.json");

    public static string PortsDirectory => Path.Combine(DataDirectory, "ports");

    public static string PortsFile => Path.Combine(PortsDirectory, "ports.json");

    public static string MonsoonDirectory => Path.Combine(DataDirectory, "monsoon");

    public static string RoutesFile => Path.Combine(MonsoonDirectory, "routes.json");

    public static string RecipesDirectory => Path.Combine(DataDirectory, "recipes");

    public static string UpkeepFile => Path.Combine(RecipesDirectory, "upkeep.json");

    public static string ProductionFile => Path.Combine(RecipesDirectory, "production.json");

    public static string PolicyDirectory => Path.Combine(DataDirectory, "policy");

    public static string PoliciesFile => Path.Combine(PolicyDirectory, "policies.json");

    public static string HistoricalEventsFile => Path.Combine(PolicyDirectory, "historical_events.json");

    public static string GoodsDirectory => Path.Combine(DataDirectory, "goods");

    public static string GoodsFile => Path.Combine(GoodsDirectory, "goods.json");
}
