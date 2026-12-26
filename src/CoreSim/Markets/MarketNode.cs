using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Logistics;

namespace SilverCopper.CoreSim.Markets;

/// <summary>
/// A market node at a port. Holds one <see cref="OrderBook"/> per good.
/// The live order book is readable only by agents physically present at the port
/// (ARCHITECTURE.md ﾧ6). Remote prices come only from the MarketIntelCache.
/// </summary>
public sealed class MarketNode
{
    public string PortId { get; }

    /// <summary>
    /// The market copper price at this node: how many milligrams of pure copper one
    /// wen buys. This is the ruler used to compare a coin's intrinsic copper mass
    /// against its nominal face value (ARCHITECTURE.md §4.3). A low value (expensive
    /// copper) makes private melt profitable; a high value (cheap copper) makes
    /// private mint profitable.
    /// </summary>
    public long CopperMgPerWen { get; set; }

    private readonly Dictionary<GoodId, OrderBook> _books = new();

    public MarketNode(string portId)
    {
        if (string.IsNullOrWhiteSpace(portId))
        {
            throw new ArgumentException("Port ID must not be empty.", nameof(portId));
        }

        PortId = portId;
    }

    /// <summary>
    /// Gets (creating if needed) the order book for a good at this node.
    /// </summary>
    public OrderBook BookFor(GoodId good)
    {
        if (!_books.TryGetValue(good, out var book))
        {
            book = new OrderBook(good, PortId);
            _books[good] = book;
        }

        return book;
    }

    public bool TryGetBook(GoodId good, out OrderBook book) => _books.TryGetValue(good, out book!);

    /// <summary>
    /// Finds and removes an order by ID across all books. Returns true if found and removed.
    /// </summary>
    public bool RemoveOrder(long orderId)
    {
        foreach (var book in _books.Values.OrderBy(b => b.Good.Value))
        {
            if (book.RemoveOrder(orderId))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Runs one clearing round: currency delivery per book, then barter across books.
    /// </summary>
    public IReadOnlyList<Trade> Clear(StorageRegistry storage, Dictionary<long, CurrencyLot> lots, Dictionary<long, GoodStack> stacks, WorldIdAllocator ids)
    {
        var trades = new List<Trade>();

        // Currency delivery: clear each book independently
        foreach (var book in _books.Values.OrderBy(b => b.Good.Value))
        {
            trades.AddRange(book.Clear(storage, lots, stacks, ids));
        }

        // Barter: match across books
        ClearBarter(storage, stacks, trades, ids);

        return trades;
    }

    private void ClearBarter(StorageRegistry storage, Dictionary<long, GoodStack> stacks, List<Trade> trades, WorldIdAllocator ids)
    {
        // Collect all resting barter orders across all books
        var allBarter = _books.Values.SelectMany(b => b.GetBarterOrders()).ToList();
        var buys = allBarter.Where(o => o.Side == OrderSide.Buy).ToList();
        var sells = allBarter.Where(o => o.Side == OrderSide.Sell).ToList();

        // Group by numeraire currency
        var buysByNumeraire = buys.GroupBy(b => b.Numeraire).ToDictionary(g => g.Key, g => g.ToList());
        var sellsByNumeraire = sells.GroupBy(s => s.Numeraire).ToDictionary(g => g.Key, g => g.ToList());

        foreach (var numeraire in buysByNumeraire.Keys.Intersect(sellsByNumeraire.Keys).OrderBy(k => k.Value))
        {
            var numBuys = buysByNumeraire[numeraire];
            var numSells = sellsByNumeraire[numeraire];

            numBuys.Sort((a, b) => b.NumerairePerUnit.CompareTo(a.NumerairePerUnit));
            numSells.Sort((a, b) => a.NumerairePerUnit.CompareTo(b.NumerairePerUnit));

            int buyIdx = 0;
            int sellIdx = 0;

            while (buyIdx < numBuys.Count && sellIdx < numSells.Count)
            {
                var buy = numBuys[buyIdx];
                var sell = numSells[sellIdx];

                // Match: buy wants what sell offers, and sell wants what buy offers
                if (buy.WantsGood != sell.Good || sell.WantsGood != buy.Good)
                {
                    if (buy.NumerairePerUnit < sell.NumerairePerUnit)
                    {
                        buyIdx++;
                    }
                    else
                    {
                        sellIdx++;
                    }
                    continue;
                }

                if (buy.NumerairePerUnit < sell.NumerairePerUnit)
                {
                    break;
                }

                long tradeQty = Math.Min(
                    Math.Min(buy.EscrowedStack.Quantity, sell.EscrowedStack.Quantity),
                    Math.Min(buy.WantsQuantity, sell.WantsQuantity));

                if (tradeQty <= 0)
                {
                    break;
                }

                ExecuteBarterTrade(buy, sell, tradeQty, storage, stacks, trades, ids);

                // ExecuteBarterTrade reduces the escrowed stacks by tradeQty and
                // delivers tradeQty to the counterparty. Only the remaining want
                // quantity is decremented here.
                buy.WantsQuantity -= tradeQty;
                sell.WantsQuantity -= tradeQty;

                if (buy.EscrowedStack.Quantity == 0 || buy.WantsQuantity == 0)
                {
                    buy.MarkFilled();
                    buyIdx++;
                }

                if (sell.EscrowedStack.Quantity == 0 || sell.WantsQuantity == 0)
                {
                    sell.MarkFilled();
                    sellIdx++;
                }
            }
        }
    }

    private void ExecuteBarterTrade(
        BarterOrder buy,
        BarterOrder sell,
        long tradeQty,
        StorageRegistry storage,
        Dictionary<long, GoodStack> stacks,
        List<Trade> trades,
        WorldIdAllocator ids)
    {
        var buyerWarehouse = new StorageLocation(StorageKind.Warehouse, $"wh_{buy.OwnerHouseId}");
        var sellerWarehouse = new StorageLocation(StorageKind.Warehouse, $"wh_{sell.OwnerHouseId}");

        // Deliver tradeQty of the buy's good to the seller, and tradeQty of the
        // sell's good to the buyer. The escrowed stacks keep the untraded remainder.
        var deliveredBuy = new GoodStack(
            ids.Next(), buy.EscrowedStack.Good, tradeQty, buy.EscrowedStack.QualityBps);
        buy.EscrowedStack.RemoveQuantity(tradeQty);
        stacks[deliveredBuy.StackId] = deliveredBuy;
        storage.RegisterStack(deliveredBuy, sellerWarehouse);

        var deliveredSell = new GoodStack(
            ids.Next(), sell.EscrowedStack.Good, tradeQty, sell.EscrowedStack.QualityBps);
        sell.EscrowedStack.RemoveQuantity(tradeQty);
        stacks[deliveredSell.StackId] = deliveredSell;
        storage.RegisterStack(deliveredSell, buyerWarehouse);

        trades.Add(new Trade(
            buy.OrderId,
            sell.OrderId,
            buy.OwnerHouseId,
            sell.OwnerHouseId,
            buy.Good,
            tradeQty,
            null,
            null,
            deliveredBuy.StackId,
            deliveredSell.StackId,
            TradeKind.Barter));
    }

    public IReadOnlyCollection<GoodId> Goods => _books.Keys;
}
