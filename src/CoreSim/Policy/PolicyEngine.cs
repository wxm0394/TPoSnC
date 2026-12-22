using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Navigation;

namespace SilverCopper.CoreSim.Policy;

/// <summary>
/// The authoritative policy engine. Runs in the headless core; Godot statecharts
/// only mirror visible state and send commands.
/// </summary>
public sealed class PolicyEngine
{
    private readonly Dictionary<long, Shinpai> _shinpai = new();
    private readonly Dictionary<long, DebtContract> _debts = new();
    private long _nextShinpaiId = 1;
    private long _nextDebtId = 1;

    public IReadOnlyDictionary<long, Shinpai> Shinpai => _shinpai;
    public IReadOnlyDictionary<long, DebtContract> Debts => _debts;

    /// <summary>
    /// Issues a new Shinpai to a trading house.
    /// </summary>
    public Shinpai IssueShinpai(string houseId, int validMonths, long currentTick)
    {
        var shinpai = new Shinpai(_nextShinpaiId++, houseId, validMonths, currentTick);
        _shinpai[shinpai.Id] = shinpai;
        return shinpai;
    }

    /// <summary>
    /// Checks if a ship may enter Nagasaki (requires valid Shinpai).
    /// </summary>
    public bool CanEnterNagasaki(string houseId, long currentTick)
    {
        foreach (var s in _shinpai.Values)
        {
            if (s.HolderHouseId == houseId && s.IsValidAt(currentTick))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Executes "先铜后帑" (copper first, treasury later) at the specified port.
    /// Forces a ratio of foreign copper (GoodStack) into the customs warehouse
    /// and creates a DebtContract for future silver payment.
    /// </summary>
    public DebtContract ExecuteCopperFirst(
        string houseId,
        string customsOfficeId,
        GoodStack copperStack,
        long promisedSilverLotId,
        long currentTick,
        int dueDelayDays)
    {
        // The copper is moved to the customs warehouse (handled by caller via StorageRegistry).
        // Here we just create the debt contract.
        var debt = new DebtContract(
            _nextDebtId++,
            houseId,
            customsOfficeId,
            promisedSilverLotId,
            currentTick + dueDelayDays);

        _debts[debt.Id] = debt;
        return debt;
    }

    /// <summary>
    /// Settles due debt contracts by transferring the promised silver lot
    /// from the customs warehouse to the creditor house.
    /// </summary>
    public void SettleDueDebts(long currentTick, StorageRegistry registry)
    {
        foreach (var debt in _debts.Values)
        {
            if (debt.IsDueAt(currentTick))
            {
                // The actual lot transfer is done by the caller using StorageRegistry.
                // Here we just mark the contract.
                debt.MarkSettled();
            }
        }
    }

    /// <summary>
    /// Marks overdue debts (no negative balances, no auto-reversal of copper).
    /// </summary>
    public void MarkOverdueDebts(long currentTick)
    {
        foreach (var debt in _debts.Values)
        {
            if (currentTick > debt.DueTick && !debt.IsSettled && !debt.IsOverdue)
            {
                debt.MarkOverdue();
            }
        }
    }
}
