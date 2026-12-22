namespace SilverCopper.CoreSim.Metrology;

/// <summary>
/// A mass unit definition loaded from <c>data/metrology/units.json</c>.
/// </summary>
public sealed class UnitDefinition
{
    public string Id { get; }

    public string Name { get; }

    public long Milligrams { get; }

    public UnitDefinition(string id, string name, long milligrams)
    {
        Id = id;
        Name = name;
        Milligrams = milligrams;
    }
}
