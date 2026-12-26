using System;
using System.Collections.Generic;
using System.Linq;
using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Logistics;

namespace SilverCopper.CoreSim.Markets;

/// <summary>
/// Order book for a single good at a single market node.
/// Currency-delivery orders match bids and asks in price-time priority.
/// Barter orders match compatible swap ratios.
/// Storage transfers and escrow management are handled during match execution by the MarketNode (ARCHITECTURE.md ﾧ5).
/// </summary>
public sealed class OrderBook
{
    private readonly List<CurrencyDeliveryOrder> _bids = new();
    private readonly List<CurrencyDeliveryOrder> _asks = new();
    private readonly List<BarterOrder> _barterOrders = new();

    public GoodId Good { get; }
    public string MarketId { get; }
    public IReadOnlyList<CurrencyDeliveryOrder> Bids => _bids;
    public IReadOnlyList<CurrencyDeliveryOrder> Asks => _asks;
    public IReadOnlyList<BarterOrder> BarterOrders => _barterOrders;

    public OrderBook(GoodId good, string marketId = "")
    {
        Good = good;
        MarketId = marketId ?? "";
    }

    public void AddOrder(Order order)
    {
        switch (order)
        {
            case CurrencyDeliveryOrder cdo:
                AddCurrencyDeliveryOrder(cdo);
                break;
            case BarterOrder bo:
                _barterOrders.Add(bo);
                break;
            default:
                throw new ArgumentException($"Unsupported order type: {order.GetType().Name}");
        }
    }

    private void AddCurrencyDeliveryOrder(CurrencyDeliveryOrder order)
    {
        if (order.Good != Good)
        {
            throw new ArgumentException($"Order good {order.Good} does not match book good {Good}");
        }

        if (order.Side == OrderSide.Buy)
        {
            _bids.Add(order);
            // Highest bid price first, then earlier PlacedTick
            _bids.Sort((a, b) =>
            {
                int priceCmp = b.PricePerUnit.Count.CompareTo(a.PricePerUnit.Count);
                return priceCmp != 0 ? priceCmp : a.PlacedTick.CompareTo(b.PlacedTick);
            });
        }
        else
        {
            _asks.Add(order);
            // Lowest ask price first, then earlier PlacedTick
            _asks.Sort((a, b) =>
            {
                int priceCmp = a.PricePerUnit.Count.CompareTo(a.PricePerUnit.Count);
                return priceCmp != 0 ? priceCmp : a.PlacedTick.CompareTo(b.PlacedTick);
            });
        }
    }

    public bool CancelOrder(long orderId) => RemoveOrder(orderId);

    public bool RemoveOrder(long orderId)
    {
        int bidIdx = _bids.FindIndex(o => o.OrderId == orderId);
        if (bidIdx >= 0)
        {
            _bids[bidIdx].Cancel();
            _bids.RemoveAt(bidIdx);
            return true;
        }

        int askIdx = _asks.FindIndex(o => o.OrderId == orderId);
        if (askIdx >= 0)
        {
            _asks[askIdx].Cancel();
            _asks.RemoveAt(askIdx);
            return true;
        }

        int barterIdx = _barterOrders.FindIndex(o => o.OrderId == orderId);
        if (barterIdx >= 0)
        {
            _barterOrders[barterIdx].Cancel();
            _barterOrders.RemoveAt(barterIdx);
            return true;
        }

        return false;
    }

    public IReadOnlyList<BarterOrder> GetBarterOrders()
    {
        return _barterOrders.Where(o => !o.IsFilled && !o.IsCancelled).ToList().AsReadOnly();
    }

    public IReadOnlyList<Order> GetOrders()
    {
        var list = new List<Order>();
        list.AddRange(_bids.Where(o => !o.IsFilled && !o.IsCancelled));
        list.AddRange(_asks.Where(o => !o.IsFilled && !o.IsCancelled));
        list.AddRange(_barterOrders.Where(o => !o.IsFilled && !o.IsCancelled));
        return list.AsReadOnly();
    }

    /// <summary>
    /// Clears eligible trades in this order book, executing transfers against storage.
    /// Returns the trades executed in this clearing cycle.
    /// </summary>
    public IReadOnlyList<Trade> Clear(
        StorageRegistry storage,
        Dictionary<long, CurrencyLot> lots,
        Dictionary<long, GoodStack> stacks,
        WorldIdAllocator ids)
    {
        var trades = new List<Trade>();
        trades.AddRange(ClearCurrencyDelivery(storage, lots, stacks, ids));
        return trades;
    }

    private List<Trade> ClearCurrencyDelivery(
        StorageRegistry storage,
        Dictionary<long, CurrencyLot> lots,
        Dictionary<long, GoodStack> stacks,
        WorldIdAllocator ids)
    {
        var trades = new List<Trade>();

        while (_bids.Count > 0 && _asks.Count > 0)
        {
            var bestBid = _bids[0];
            var bestAsk = _asks[0];

            // Check price crossing: bid price must be >= ask price
            if (bestBid.PricePerUnit.Count < bestAsk.PricePerUnit.Count)
            {
                break; // No cross, standard auction clearing ends
            }

            // Match at minimum quantity
            long tradeQty = Math.Min(bestBid.Quantity, bestAsk.Quantity);

            ExecuteCurrencyDeliveryTrade(bestBid, bestAsk, tradeQty, storage, lots, stacks, trades, ids);

            bestBid.Quantity -= tradeQty;
            bestAsk.Quantity -= tradeQty;

            if (bestBid.Quantity == 0)
            {
                bestBid.MarkFilled();
                _bids.RemoveAt(0);
            }

            if (bestAsk.Quantity == 0)
            {
                bestAsk.MarkFilled();
                _asks.RemoveAt(0);
            }
        }

        return trades;
    }

    private void ExecuteCurrencyDeliveryTrade(
        CurrencyDeliveryOrder buy,
        CurrencyDeliveryOrder sell,
        long tradeQty,
        StorageRegistry storage,
        Dictionary<long, CurrencyLot> lots,
        Dictionary<long, GoodStack> stacks,
        List<Trade> trades,
        WorldIdAllocator ids)
    {
        if (buy.EscrowedLot is null || sell.EscrowedStack is null)
        {
            throw new InvalidOperationException("Currency delivery trade requires both escrowed lot and stack.");
        }

        // Price improvement: trade executes at the resting sell order's price (passive ask price)
        var settlementPrice = sell.PricePerUnit;
        long paymentCount = tradeQty * settlementPrice.Count;

        var buyerEscrowLocation = buy.EscrowLocation;
        var sellerWarehouse = new StorageLocation(StorageKind.Warehouse, $"wh_{sell.OwnerHouseId}");

        // Handle buyer's escrowed currency lot splitting/transfer
        CurrencyLot tradedLot;
        if (tradeQty == buy.Quantity)
        {
            // Full fill of buy order: transfer entire lot to seller's warehouse
            tradedLot = buy.EscrowedLot;
            storage.TransferLot(tradedLot.LotId, sellerWarehouse);
        }
        else
        {
            // Partial fill: split the lot by the filled fraction. LotSplitter.Split
            // produces two brand-new lots (traded and remainder) with fresh IDs; the
            // original escrowed lot is consumed and must be unregistered.
            long totalWeight = buy.EscrowedLot.Weight.Milligrams;
            long tradedWeight = totalWeight * tradeQty / buy.Quantity;
            long remainderWeight = totalWeight - tradedWeight;

            if (tradedWeight <= 0 || remainderWeight <= 0)
            {
                throw new InvalidOperationException("Split would produce zero-weight lot.");
            }

            var (traded, remainder) = LotSplitter.Split(buy.EscrowedLot, tradedWeight, ids.Next());
            tradedLot = traded;

            // The original escrowed lot no longer exists; unregister it and drop it
            // from the lots dictionary.
            storage.UnregisterLot(buy.EscrowedLot.LotId);
            lots.Remove(buy.EscrowedLot.LotId);

            // Register both new lots: the remainder stays in the buyer's escrow,
            // the traded portion is delivered to the seller's warehouse.
            lots[remainder.LotId] = remainder;
            storage.RegisterLot(remainder, buyerEscrowLocation);

            lots[tradedLot.LotId] = tradedLot;
            storage.RegisterLot(tradedLot, sellerWarehouse);
        }

        var sellerEscrowLocation = sell.EscrowLocation;
        var buyerWarehouse = new StorageLocation(StorageKind.Warehouse, $"wh_{buy.OwnerHouseId}");

        // Handle seller's escrowed good stack splitting/transfer
        GoodStack tradedStack;
        if (tradeQty == sell.Quantity)
        {
            // Full fill of sell order: transfer entire stack to buyer's warehouse
            tradedStack = sell.EscrowedStack;
            storage.TransferStack(tradedStack.StackId, buyerWarehouse);
        }
        else
        {
            // Partial fill: remove tradeQty from seller's escrowed stack, create new stack for traded portion
            sell.EscrowedStack.RemoveQuantity(tradeQty);
            tradedStack = new GoodStack(ids.Next(), sell.EscrowedStack.Good, tradeQty, sell.EscrowedStack.QualityBps);
            stacks[tradedStack.StackId] = tradedStack;
            storage.RegisterStack(tradedStack, buyerWarehouse);
        }

        trades.Add(new Trade(
            buy.OrderId,
            sell.OrderId,
            buy.OwnerHouseId,
            sell.OwnerHouseId,
            Good,
            tradeQty,
            settlementPrice,
            tradedLot.LotId,
            tradedStack.StackId,
            sell.EscrowedStack.StackId,
            TradeKind.CurrencyDelivery));
    }
}

public enum TradeKind
{
    CurrencyDelivery,
    Barter
}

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
