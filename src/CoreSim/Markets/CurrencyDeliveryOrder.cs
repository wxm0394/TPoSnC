using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Logistics;

namespace SilverCopper.CoreSim.Markets;

/// <summary>
/// A currency-delivery order (货币交割). The buyer escrows one or more
/// <see cref="CurrencyLot"/>; the seller escrows a <see cref="GoodStack"/>.
/// On fill, the lots transfer to the seller and the goods to the buyer.
/// </summary>
public sealed class CurrencyDeliveryOrder : Order
{
    /// <summary>
    /// The currency lot the buyer escrowed. Null for a sell order (the seller
    /// escrows goods instead).
    /// </summary>
    public CurrencyLot? EscrowedLot { get; }

    /// <summary>
    /// The good stack the seller escrowed. Null for a buy order (the buyer
    /// escrows currency instead).
    /// </summary>
    public GoodStack? EscrowedStack { get; }

    /// <summary>
    /// The quantity of the good the order is for (buy: how much the buyer wants;
    /// sell: how much the seller offers). Decreases as the order is partially filled.
    /// </summary>
    public long Quantity { get; internal set; }

    /// <summary>
    /// The price the buyer is willing to pay, or the seller asks, expressed as
    /// nominal amount of the pricing currency per unit of good.
    /// </summary>
    public NominalAmount PricePerUnit { get; }

    private CurrencyDeliveryOrder(
        long orderId,
        long ownerHouseId,
        OrderSide side,
        GoodId good,
        StorageLocation escrowLocation,
        long placedTick,
        CurrencyLot? escrowedLot,
        GoodStack? escrowedStack,
        long quantity,
        NominalAmount pricePerUnit)
        : base(orderId, ownerHouseId, side, OrderType.CurrencyDelivery, good, escrowLocation, placedTick)
    {
        EscrowedLot = escrowedLot;
        EscrowedStack = escrowedStack;
        Quantity = quantity;
        PricePerUnit = pricePerUnit;
    }

    /// <summary>
    /// Creates a buy order: the buyer escrows a currency lot and wants a quantity
    /// of the good at a price per unit.
    /// </summary>
    public static CurrencyDeliveryOrder Buy(
        long orderId,
        long ownerHouseId,
        GoodId good,
        StorageLocation escrowLocation,
        long placedTick,
        CurrencyLot escrowedLot,
        long quantity,
        NominalAmount pricePerUnit)
    {
        if (quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), "Buy quantity must be positive.");
        }

        return new CurrencyDeliveryOrder(
            orderId, ownerHouseId, OrderSide.Buy, good, escrowLocation, placedTick,
            escrowedLot, null, quantity, pricePerUnit);
    }

    /// <summary>
    /// Creates a sell order: the seller escrows a good stack and asks a price per unit.
    /// </summary>
    public static CurrencyDeliveryOrder Sell(
        long orderId,
        long ownerHouseId,
        GoodId good,
        StorageLocation escrowLocation,
        long placedTick,
        GoodStack escrowedStack,
        long quantity,
        NominalAmount pricePerUnit)
    {
        if (quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), "Sell quantity must be positive.");
        }

        if (quantity > escrowedStack.Quantity)
        {
            throw new ArgumentOutOfRangeException(
                nameof(quantity), "Sell quantity cannot exceed the escrowed stack quantity.");
        }

        return new CurrencyDeliveryOrder(
            orderId, ownerHouseId, OrderSide.Sell, good, escrowLocation, placedTick,
            null, escrowedStack, quantity, pricePerUnit);
    }
}
