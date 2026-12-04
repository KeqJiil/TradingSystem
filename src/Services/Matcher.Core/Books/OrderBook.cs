using Matcher.Core.Enums;

namespace Matcher.Core.Books;

internal sealed class OrderBook(OrderPool pool, int maxLevels)
{
    public BookSide Bids { get; } = new(false, maxLevels);
    public BookSide Asks { get; } = new(true, maxLevels);

    public int Fill(OrderSide side, long limitPrice, int maxQuantity, out Guid counterOrderId, out long price)
    {
        var bookSide = side == OrderSide.Buy ? Asks : Bids;

        price = -1;
        counterOrderId = Guid.Empty;

        if (bookSide.IsEmpty) return 0;

        ref var peeked = ref bookSide.Peek();

        if (ComparePrice(limitPrice, peeked.Price, side == OrderSide.Buy)) return 0;

        ref var head = ref pool.Get(peeked.Head);
        var q = Math.Min(head.Remaining, maxQuantity);

        counterOrderId = head.OrderId;
        price = peeked.Price;

        head.Reduce(q);
        peeked.Quantity -= q;

        if (head.Remaining == 0)
        {
            var oldHeadIdx = peeked.Head;
            peeked.Head = head.Next;
            if (peeked.Head == -1) peeked.Tail = -1;
            if (peeked.Head != -1) pool.Get(peeked.Head).Prev = -1;
            pool.Return(ref oldHeadIdx);
        }

        if (peeked.Head == -1) bookSide.PopLevel();

        return q;
    }

    public Errors Apply(in RestingOrder order, out int slot)
    {
        slot = -1;

        var poolIdx = pool.Rent(order);
        slot = poolIdx;
        if (poolIdx == -1) return Errors.CapacityExceeded;

        var side = order.Side == OrderSide.Buy ? Bids : Asks;

        var priceLevel = new PriceLevel(order.Price, 0, -1, -1);
        var result = side.AddLevel(in priceLevel, out var idx);

        if (result != Errors.None)
        {
            pool.Return(ref poolIdx);
            slot = poolIdx;
            return result;
        }

        ref var level = ref side[idx];
        Enqueue(ref level, poolIdx);

        return Errors.None;
    }

    public bool CanFill(OrderSide takerSide, long limitPrice, int quantity)
    {
        var bookSide = takerSide == OrderSide.Buy ? Asks : Bids;
        var totalQuantity = 0;

        for (var i = bookSide.Count - 1; i >= 0; i--)
        {
            ref readonly var top = ref bookSide[i];
            if (ComparePrice(limitPrice, top.Price, takerSide == OrderSide.Buy)) break;
            totalQuantity += top.Quantity;
            if (totalQuantity >= quantity) return true;
        }

        return false;
    }

    private void Enqueue(ref PriceLevel level, int slot)
    {
        ref var order = ref pool.Get(slot);
        order.Next = -1;
        order.Prev = level.Tail;

        if (level.Tail == -1)
            level.Head = slot;
        else
            pool.Get(level.Tail).Next = slot;

        level.Tail = slot;
        level.Quantity += order.Remaining;
    }

    private static bool ComparePrice(long left, long right, bool asks)
    {
        return asks ? left < right : left > right;
    }
}