namespace SilverCopper.CoreSim.Logistics;

/// <summary>
/// A stack of physical goods (silk, rice, copper ingots, lead, sea cucumber, live pigs,
/// provisions, etc.) with quantity and quality. This is NOT a currency lot.
/// </summary>
public sealed class GoodStack
{
    public long StackId { get; }

    public GoodId Good { get; }

    public long Quantity { get; private set; }

    public int QualityBps { get; }

    public GoodStack(long stackId, GoodId good, long quantity, int qualityBps = 10000)
    {
        if (stackId < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(stackId), "Stack ID must be non-negative.");
        }

        if (quantity < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity cannot be negative.");
        }

        if (qualityBps < 0 || qualityBps > 10000)
        {
            throw new ArgumentOutOfRangeException(nameof(qualityBps), "Quality must be in 0..10000.");
        }

        StackId = stackId;
        Good = good;
        Quantity = quantity;
        QualityBps = qualityBps;
    }

    public void AddQuantity(long amount)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Cannot add negative quantity.");
        }

        Quantity += amount;
    }

    public void RemoveQuantity(long amount)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Cannot remove negative quantity.");
        }

        if (amount > Quantity)
        {
            throw new InvalidOperationException("Cannot remove more than available quantity.");
        }

        Quantity -= amount;
    }

    public override string ToString() => $"Stack#{StackId}[{Good}] qty={Quantity} qual={QualityBps}bps";
}
