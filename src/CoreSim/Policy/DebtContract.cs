namespace SilverCopper.CoreSim.Policy;

/// <summary>
/// A debt contract (债务契约) — not a negative balance.
/// Creditor is the trading house, debtor is the customs office.
/// The contract specifies the exact batch (CurrencyLot) to be delivered at DueTick.
/// </summary>
public sealed class DebtContract
{
    public long Id { get; }

    public string CreditorHouseId { get; }

    public string DebtorOfficeId { get; }

    public long PromisedLotId { get; }

    public long DueTick { get; }

    public bool IsSettled { get; private set; }

    public bool IsOverdue { get; private set; }

    public DebtContract(
        long id,
        string creditorHouseId,
        string debtorOfficeId,
        long promisedLotId,
        long dueTick)
    {
        Id = id;
        CreditorHouseId = creditorHouseId;
        DebtorOfficeId = debtorOfficeId;
        PromisedLotId = promisedLotId;
        DueTick = dueTick;
    }

    public void MarkSettled() => IsSettled = true;

    public void MarkOverdue() => IsOverdue = true;

    public bool IsDueAt(long tick) => tick >= DueTick && !IsSettled && !IsOverdue;
}
