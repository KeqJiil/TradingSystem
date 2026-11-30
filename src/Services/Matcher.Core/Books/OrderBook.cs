using Matcher.Core.Enums;

namespace Matcher.Core.Books;

internal sealed class OrderBook(OrderPool pool, int maxLevels)
{
    public BookSide Bids { get; } = new(false, maxLevels);
    public BookSide Asks { get; } = new(true, maxLevels);

    public Errors Fill(in RestingOrder order)
    {
        throw new NotImplementedException();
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

    private void Enqueue(ref PriceLevel level, int slot)
    {
        ref var order = ref pool.Get(slot);
        order.Next = -1;

        if (level.Tail == -1)
            level.Head = slot;
        else
            pool.Get(level.Tail).Next = slot;

        level.Tail = slot;
        level.Quantity += order.Remaining;
    }
}