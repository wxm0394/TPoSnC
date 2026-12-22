using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Logistics;

namespace SilverCopper.CoreSim.Markets;

/// <summary>
/// An order book for a single good at a single market node. Handles
/// currency-delivery orders. Barter orders are matched across books
/// by the MarketNode (ARCHITECTURE.md ﾧ5).
/// </summary>
public sealed class OrderBook
{
    public GoodId Good { get; }

    public string MarketId { get; }

    private readonly List<Order> _orders = new();

    public OrderBook(GoodId good, string marketId)
    {
        Good = good;
        MarketId = marketId;
    }

    /// <summary>
    /// Adds an order to the book. The order's escrowed item must already be
    /// registered at the order's escrow location in the StorageRegistry.
    /// </summary>
    public void AddOrder(Order order)
    {
        if (order.Good != Good)
        {
            throw new ArgumentException($"Order good {order.Good} does not match book good {Good}.");
        }

        if (order.IsFilled || order.IsCancelled)
        {
            throw new InvalidOperationException("Cannot add a filled or cancelled order.");
        }

        _orders.Add(order);
    }

    /// <summary>
    /// Removes an order from the book (e.g. on cancellation).
    /// </summary>
    public bool RemoveOrder(long orderId)
    {
        var order = _orders.FirstOrDefault(o => o.OrderId == orderId);
        if (order is null)
        {
            return false;
        }

        _orders.Remove(order);
        order.Cancel();
        return true;
    }

    /// <summary>
    /// Runs one clearing round for currency-delivery orders only.
    /// Returns the list of trades that were executed.
    /// </summary>
    public IReadOnlyList<Trade> Clear(StorageRegistry storage, Dictionary<long, CurrencyLot> lots, Dictionary<long, GoodStack> stacks)
    {
        var trades = new List<Trade>();

        var currencyBuys = _orders.OfType<CurrencyDeliveryOrder>().Where(o => o.Side == OrderSide.Buy && !o.IsFilled && !o.IsCancelled).OrderBy(o => o.OrderId).ToList();
        var currencySells = _orders.OfType<CurrencyDeliveryOrder>().Where(o => o.Side == OrderSide.Sell && !o.IsFilled && !o.IsCancelled).OrderBy(o => o.OrderId).ToList();

        ClearCurrencyDelivery(currencyBuys, currencySells, storage, lots, stacks, trades);

        return trades;
    }

    /// <summary>
    /// Returns all resting barter orders in this book.
    /// </summary>
    public IReadOnlyList<BarterOrder> GetBarterOrders() =>
        _orders.OfType<BarterOrder>().Where(o => !o.IsFilled && !o.IsCancelled).ToList().AsReadOnly();

    private void ClearCurrencyDelivery(
        List<CurrencyDeliveryOrder> buys,
        List<CurrencyDeliveryOrder> sells,
        StorageRegistry storage,
        Dictionary<long, CurrencyLot> lots,
        Dictionary<long, GoodStack> stacks,
        List<Trade> trades)
    {
        buys.Sort((a, b) => b.PricePerUnit.Count.CompareTo(a.PricePerUnit.Count));
        sells.Sort((a, b) => a.PricePerUnit.Count.CompareTo(b.PricePerUnit.Count));

        int buyIdx = 0;
        int sellIdx = 0;

        while (buyIdx < buys.Count && sellIdx < sells.Count)
        {
            var buy = buys[buyIdx];
            var sell = sells[sellIdx];

            if (buy.PricePerUnit.Currency != sell.PricePerUnit.Currency)
            {
                break;
            }

            if (buy.PricePerUnit.Count < sell.PricePerUnit.Count)
            {
                break;
            }

            long tradeQty = Math.Min(buy.Quantity, sell.Quantity);

            ExecuteCurrencyDeliveryTrade(buy, sell, tradeQty, storage, lots, stacks, trades);

            buy.Quantity -= tradeQty;
            sell.Quantity -= tradeQty;

            if (buy.Quantity == 0)
            {
                buy.MarkFilled();
                buyIdx++;
            }

            if (sell.Quantity == 0)
            {
                sell.MarkFilled();
                sellIdx++;
            }
        }
    }

    private void ExecuteCurrencyDeliveryTrade(
        CurrencyDeliveryOrder buy,
        CurrencyDeliveryOrder sell,
        long tradeQty,
        StorageRegistry storage,
        Dictionary<long, CurrencyLot> lots,
        Dictionary<long, GoodStack> stacks,
        List<Trade> trades)
    {
        if (buy.EscrowedLot is null || sell.EscrowedStack is null)
        {
            throw new InvalidOperationException("Currency delivery trade requires both escrowed lot and stack.");
        }

        var sellerWarehouse = new StorageLocation(StorageKind.Warehouse, $"wh_{sell.OwnerHouseId}");
        storage.TransferLot(buy.EscrowedLot.LotId, sellerWarehouse);

        var buyerWarehouse = new StorageLocation(StorageKind.Warehouse, $"wh_{buy.OwnerHouseId}");
        storage.TransferStack(sell.EscrowedStack.StackId, buyerWarehouse);

        trades.Add(new Trade(
            buy.OrderId,
            sell.OrderId,
            buy.OwnerHouseId,
            sell.OwnerHouseId,
            Good,
            tradeQty,
            buy.PricePerUnit,
            buy.EscrowedLot.LotId,
            sell.EscrowedStack.StackId,
            sell.EscrowedStack.StackId,
            TradeKind.CurrencyDelivery));
    }

    public IReadOnlyList<Order> GetOrders() => _orders.AsReadOnly();
}

/// <summary>
/// The kind of trade executed.
/// </summary>
public enum TradeKind
{
    CurrencyDelivery,
    Barter
}

/// <summary>
/// A record of a single executed trade.
/// </summary>
public sealed record Trade(
    long BuyOrderId,
    long SellOrderId,
    long BuyerHouseId,
    long SellerHouseId,
    GoodId Good,
    long Quantity,
    NominalAmount? PricePerUnit,
    long? CurrencyLotId,
    long BuyStackId,
    long SellStackId,
    TradeKind Kind);
