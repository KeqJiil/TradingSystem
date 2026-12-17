using Matcher.Core.Enums;

namespace Matcher.Core.Books;

internal sealed class OrderBook(OrderPool pool, int maxLevels)
{
    public BookSide Bids { get; } = new(false, maxLevels);
    public BookSide Asks { get; } = new(true, maxLevels);

    public int Fill(OrderSide side, long limitPrice, int maxQuantity, out Guid counterOrderId, out long price, out int oldHeadIdx)
    {
        var bookSide = side == OrderSide.Buy ? Asks : Bids;

        oldHeadIdx = -1;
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
            oldHeadIdx = peeked.Head;
            peeked.Head = head.Next;
            if (peeked.Head == -1) peeked.Tail = -1;
            if (peeked.Head != -1) pool.Get(peeked.Head).Prev = -1;
        }

        if (peeked.Head == -1) bookSide.PopLevel();

        return q;
    }

    public Errors Link(int slot)
    {
        var order = pool.Get(slot);

        var side = order.Side == OrderSide.Buy ? Bids : Asks;

        var priceLevel = new PriceLevel(order.Price, 0, -1, -1);
        var result = side.AddLevel(in priceLevel, out var idx);

        if (result != Errors.None)
        {
            return result;
        }

        ref var level = ref side[idx];
        Enqueue(ref level, slot);

        return Errors.None;
    }

    public Errors Unlink(int slot)
    {
        ref readonly var order = ref pool.Get(slot);

        var side = order.Side == OrderSide.Buy ? Bids : Asks;

        var res = side.FindLevel(order.Price, out var idx);
        if (res != Errors.None) FailFast.Fatal("Unreachable area due to causal dependencies!");
        
        ref var level = ref side[idx];
        
        var prev = order.Prev;
        var next = order.Next;

        if (prev != -1) pool.Get(prev).Next = next;
        else level.Head = next;

        if (next != -1) pool.Get(next).Prev = prev;
        else level.Tail = prev;
        
        level.Quantity -= order.Remaining;
        if (level.Head == -1) side.RemoveLevel(idx);
        return Errors.None;
    }

    public bool CanFill(OrderSide takerSide, long limitPrice, int quantity, Guid userId)
    {
        var bookSide = takerSide == OrderSide.Buy ? Asks : Bids;
        var totalQuantity = 0;

        for (var i = bookSide.Count - 1; i >= 0; i--)
        {
            ref readonly var top = ref bookSide[i];
            if (ComparePrice(limitPrice, top.Price, takerSide == OrderSide.Buy)) break;
            for (var s = top.Head; s != -1;)
            {
                ref readonly var order = ref pool.Get(s);
                if (order.UserId != userId)
                {
                    totalQuantity += order.Remaining;
                    if (totalQuantity >= quantity) return true;
                }

                s = order.Next;
            }
        }

        return false;
    }

    public int PeekBest(OrderSide takerSide, long limit)
    {
        var side = takerSide == OrderSide.Buy ? Asks : Bids;
        if (side.IsEmpty) return -1;

        ref readonly var peeked = ref side.Peek();
        if (ComparePrice(limit, peeked.Price, takerSide == OrderSide.Buy)) return -1;

        return peeked.Head;
    }

    public int CollectDay(Span<int> slots, BookSide side, int count = 0)
    {
        for (var i = side.Count - 1; i >= 0; i--)
        {
            var slot = side[i].Head;
            while (slot != -1)
            {
                ref readonly var item = ref pool.Get(slot);
                if (item.Tif == TimeInForce.Day)
                {
                    slots[count++] = slot;
                }

                slot = item.Next;
            }
        }

        return count;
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