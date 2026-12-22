using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Logistics;

namespace SilverCopper.CoreSim.Markets;

/// <summary>
/// A barter order (代物替). Both sides escrow a <see cref="GoodStack"/>. A currency
/// (e.g. Japanese 丁银) is used only as a pricing numeraire to compare whether the
/// two sides' quotes cross. The numeraire currency is never transferred and the
/// port's silver stock is unchanged. This is NOT a virtual sell-then-buy.
/// </summary>
public sealed class BarterOrder : Order
{
    /// <summary>
    /// The good stack this order escrows (the good being offered or sought).
    /// </summary>
    public GoodStack EscrowedStack { get; }

    /// <summary>
    /// The good this order wants in exchange.
    /// </summary>
    public GoodId WantsGood { get; }

    /// <summary>
    /// The quantity of <see cref="WantsGood"/> this order wants in exchange.
    /// Decreases as the order is partially filled.
    /// </summary>
    public long WantsQuantity { get; internal set; }

    /// <summary>
    /// The numeraire currency used only for pricing (never transferred).
    /// </summary>
    public CurrencyId Numeraire { get; }

    /// <summary>
    /// The value of one unit of <see cref="Good"/> in numeraire units, used to
    /// compare quotes. For a buy order this is the max the buyer will give; for a
    /// sell order this is the min the seller will accept.
    /// </summary>
    public long NumerairePerUnit { get; }

    private BarterOrder(
        long orderId,
        long ownerHouseId,
        OrderSide side,
        GoodId good,
        StorageLocation escrowLocation,
        long placedTick,
        GoodStack escrowedStack,
        GoodId wantsGood,
        long wantsQuantity,
        CurrencyId numeraire,
        long numerairePerUnit)
        : base(orderId, ownerHouseId, side, OrderType.Barter, good, escrowLocation, placedTick)
    {
        EscrowedStack = escrowedStack;
        WantsGood = wantsGood;
        WantsQuantity = wantsQuantity;
        Numeraire = numeraire;
        NumerairePerUnit = numerairePerUnit;
    }

    /// <summary>
    /// Creates a barter order. The escrowed stack is the good being offered or
    /// sought; <paramref name="wantsGood"/> is what is wanted in exchange.
    /// </summary>
    public static BarterOrder Create(
        long orderId,
        long ownerHouseId,
        OrderSide side,
        GoodId good,
        StorageLocation escrowLocation,
        long placedTick,
        GoodStack escrowedStack,
        GoodId wantsGood,
        long wantsQuantity,
        CurrencyId numeraire,
        long numerairePerUnit)
    {
        if (escrowedStack.Quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(escrowedStack), "Escrowed stack must have positive quantity.");
        }

        if (wantsQuantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(wantsQuantity), "Wants quantity must be positive.");
        }

        if (numerairePerUnit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(numerairePerUnit), "Numeraire per unit must be positive.");
        }

        return new BarterOrder(
            orderId, ownerHouseId, side, good, escrowLocation, placedTick,
            escrowedStack, wantsGood, wantsQuantity, numeraire, numerairePerUnit);
    }
}
