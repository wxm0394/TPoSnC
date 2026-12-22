using SilverCopper.CoreSim.Currency;

namespace SilverCopper.CoreSim.Logistics;

/// <summary>
/// Registry that enforces the invariant: every <see cref="CurrencyLot"/> and
/// <see cref="GoodStack"/> resides in exactly one <see cref="StorageLocation"/>.
/// Transfers move the object from one location to another atomically.
/// </summary>
public sealed class StorageRegistry
{
    private static readonly IReadOnlySet<long> EmptySet = new HashSet<long>();

    private readonly Dictionary<long, StorageLocation> _lotLocations = new();
    private readonly Dictionary<long, StorageLocation> _stackLocations = new();

    private readonly Dictionary<StorageLocation, HashSet<long>> _lotsAt = new();
    private readonly Dictionary<StorageLocation, HashSet<long>> _stacksAt = new();

    public IReadOnlyDictionary<long, StorageLocation> LotLocations => _lotLocations;

    public IReadOnlyDictionary<long, StorageLocation> StackLocations => _stackLocations;

    /// <summary>
    /// The set of storage locations that currently hold at least one lot.
    /// Used to avoid scanning every lot when only a few locations are populated.
    /// </summary>
    public IReadOnlyCollection<StorageLocation> LocationsWithLots => _lotsAt.Keys;

    /// <summary>
    /// The set of storage locations that currently hold at least one stack.
    /// Used to avoid scanning every stack when only a few locations are populated.
    /// </summary>
    public IReadOnlyCollection<StorageLocation> LocationsWithStacks => _stacksAt.Keys;

    public void RegisterLot(CurrencyLot lot, StorageLocation location)
    {
        if (_lotLocations.ContainsKey(lot.LotId))
        {
            throw new InvalidOperationException($"Lot {lot.LotId} is already registered at {_lotLocations[lot.LotId]}.");
        }

        _lotLocations[lot.LotId] = location;
        if (!_lotsAt.TryGetValue(location, out var set))
        {
            set = new HashSet<long>();
            _lotsAt[location] = set;
        }

        set.Add(lot.LotId);
    }

    public void RegisterStack(GoodStack stack, StorageLocation location)
    {
        if (_stackLocations.ContainsKey(stack.StackId))
        {
            throw new InvalidOperationException($"Stack {stack.StackId} is already registered at {_stackLocations[stack.StackId]}.");
        }

        _stackLocations[stack.StackId] = location;
        if (!_stacksAt.TryGetValue(location, out var set))
        {
            set = new HashSet<long>();
            _stacksAt[location] = set;
        }

        set.Add(stack.StackId);
    }

    public void TransferLot(long lotId, StorageLocation newLocation)
    {
        if (!_lotLocations.TryGetValue(lotId, out var oldLocation))
        {
            throw new KeyNotFoundException($"Lot {lotId} is not registered.");
        }

        if (oldLocation == newLocation)
        {
            return;
        }

        _lotsAt[oldLocation].Remove(lotId);
        if (_lotsAt[oldLocation].Count == 0)
        {
            _lotsAt.Remove(oldLocation);
        }

        if (!_lotsAt.TryGetValue(newLocation, out var set))
        {
            set = new HashSet<long>();
            _lotsAt[newLocation] = set;
        }

        set.Add(lotId);
        _lotLocations[lotId] = newLocation;
    }

    public void TransferStack(long stackId, StorageLocation newLocation)
    {
        if (!_stackLocations.TryGetValue(stackId, out var oldLocation))
        {
            throw new KeyNotFoundException($"Stack {stackId} is not registered.");
        }

        if (oldLocation == newLocation)
        {
            return;
        }

        _stacksAt[oldLocation].Remove(stackId);
        if (_stacksAt[oldLocation].Count == 0)
        {
            _stacksAt.Remove(oldLocation);
        }

        if (!_stacksAt.TryGetValue(newLocation, out var set))
        {
            set = new HashSet<long>();
            _stacksAt[newLocation] = set;
        }

        set.Add(stackId);
        _stackLocations[stackId] = newLocation;
    }

    public StorageLocation GetLotLocation(long lotId)
    {
        if (!_lotLocations.TryGetValue(lotId, out var loc))
        {
            throw new KeyNotFoundException($"Lot {lotId} is not registered.");
        }

        return loc;
    }

    public StorageLocation GetStackLocation(long stackId)
    {
        if (!_stackLocations.TryGetValue(stackId, out var loc))
        {
            throw new KeyNotFoundException($"Stack {stackId} is not registered.");
        }

        return loc;
    }

    public IReadOnlySet<long> GetLotsAt(StorageLocation location)
    {
        if (_lotsAt.TryGetValue(location, out var set))
        {
            return set;
        }

        return EmptySet;
    }

    public IReadOnlySet<long> GetStacksAt(StorageLocation location)
    {
        if (_stacksAt.TryGetValue(location, out var set))
        {
            return set;
        }

        return EmptySet;
    }

    public void UnregisterLot(long lotId)
    {
        if (_lotLocations.TryGetValue(lotId, out var loc))
        {
            _lotsAt[loc].Remove(lotId);
            if (_lotsAt[loc].Count == 0)
            {
                _lotsAt.Remove(loc);
            }

            _lotLocations.Remove(lotId);
        }
    }

    public void UnregisterStack(long stackId)
    {
        if (_stackLocations.TryGetValue(stackId, out var loc))
        {
            _stacksAt[loc].Remove(stackId);
            if (_stacksAt[loc].Count == 0)
            {
                _stacksAt.Remove(loc);
            }

            _stackLocations.Remove(stackId);
        }
    }
}
