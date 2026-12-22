using SilverCopper.CoreSim.Logistics;

namespace SilverCopper.CoreSim.Markets;

/// <summary>
/// Which side of a trade an order represents.
/// </summary>
public enum OrderSide
{
    /// <summary>Wants to acquire the good (buys with currency or another good).</summary>
    Buy,

    /// <summary>Wants to dispose of the good (sells for currency or another good).</summary>
    Sell
}

/// <summary>
/// The two supported clearing kinds (ARCHITECTURE.md §5). A currency order
/// escrows <see cref="Currency.CurrencyLot"/> against a <see cref="GoodStack"/>. A barter
/// order escrows <see cref="GoodStack"/> on both sides, with a currency used only
/// as a pricing numeraire (never transferred).
/// </summary>
public enum OrderType
{
    /// <summary>Currency delivery: buyer escrows CurrencyLot, seller escrows GoodStack.</summary>
    CurrencyDelivery,

    /// <summary>Barter: both sides escrow GoodStack; a currency is the pricing numeraire only.</summary>
    Barter
}

/// <summary>
/// A resting order on an order book. The escrowed item (a <see cref="Currency.CurrencyLot"/>
/// for currency delivery, or a <see cref="GoodStack"/> for barter) is held in the
/// order's storage location, not in the ship or warehouse, so it cannot be double-spent.
/// </summary>
public abstract class Order
{
    public long OrderId { get; }

    public long OwnerHouseId { get; }

    public OrderSide Side { get; }

    public OrderType Type { get; }

    public GoodId Good { get; }

    /// <summary>
    /// The storage location where the escrowed item is held while the order rests.
    /// </summary>
    public StorageLocation EscrowLocation { get; }

    /// <summary>
    /// The tick at which the order was placed.
    /// </summary>
    public long PlacedTick { get; }

    public bool IsFilled { get; protected set; }

    public bool IsCancelled { get; protected set; }

    protected Order(
        long orderId,
        long ownerHouseId,
        OrderSide side,
        OrderType type,
        GoodId good,
        StorageLocation escrowLocation,
        long placedTick)
    {
        if (orderId < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(orderId), "Order ID must be non-negative.");
        }

        OrderId = orderId;
        OwnerHouseId = ownerHouseId;
        Side = side;
        Type = type;
        Good = good;
        EscrowLocation = escrowLocation;
        PlacedTick = placedTick;
    }

    public void Cancel() => IsCancelled = true;

    /// <summary>
    /// Marks the order as filled. Called by the order book during clearing.
    /// </summary>
    public void MarkFilled() => IsFilled = true;

    public override string ToString() =>
        $"Order#{OrderId}[{Type} {Side} {Good}] escrow@{EscrowLocation} filled={IsFilled} cancelled={IsCancelled}";
}
