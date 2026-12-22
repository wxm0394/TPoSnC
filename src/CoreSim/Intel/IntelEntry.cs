namespace SilverCopper.CoreSim.Intel;

/// <summary>
/// A single intelligence entry about a remote port's price. It records the
/// observation tick, the carrier ship, and the tick it was delivered to the
/// observer. Remote prices are only ever read through this cache.
/// </summary>
public sealed class IntelEntry
{
    public string PortId { get; }

    public string ItemKey { get; }

    public long QuotedPrice { get; }

    public long ObservedTick { get; }

    public long CarrierAgentId { get; }

    public long DeliveredTick { get; }

    public IntelEntry(
        string portId,
        string itemKey,
        long quotedPrice,
        long observedTick,
        long carrierAgentId,
        long deliveredTick)
    {
        PortId = portId;
        ItemKey = itemKey;
        QuotedPrice = quotedPrice;
        ObservedTick = observedTick;
        CarrierAgentId = carrierAgentId;
        DeliveredTick = deliveredTick;
    }

    public override string ToString() =>
        $"Intel[{PortId}:{ItemKey}]@{QuotedPrice} observed={ObservedTick} delivered={DeliveredTick} carrier={CarrierAgentId}";
}
