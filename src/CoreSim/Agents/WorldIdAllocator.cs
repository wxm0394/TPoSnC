namespace SilverCopper.CoreSim.Agents;

/// <summary>
/// Monotonically increasing world entity ID allocator. IDs come from a world
/// counter that is serialized into WorldState. Random GUIDs are forbidden.
/// </summary>
public sealed class WorldIdAllocator
{
    private long _next;

    public WorldIdAllocator(long next = 0)
    {
        _next = next;
    }

    public long Next()
    {
        long id = _next;
        _next++;
        return id;
    }

    public long Current => _next;
}
