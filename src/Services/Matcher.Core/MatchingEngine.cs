using Matcher.Core.Books;
using Matcher.Core.Commands;
using Matcher.Core.Enums;
using Matcher.Core.Events;

namespace Matcher.Core;

public sealed class MatchingEngine
{
    private readonly MatcherEvent[] _events;
    private int _count;
    private readonly OrderPool _pool;
    private readonly OrderBook _orderBook;

    public MatchingEngine(int poolCapacity = 10000, int bookCapacity = 10000)
    {
        _events = new MatcherEvent[poolCapacity + 2];
        _pool = new OrderPool(poolCapacity);
        _orderBook = new OrderBook(_pool, bookCapacity);
    }

    public ReadOnlySpan<MatcherEvent> Process(in IncomingEvent cmd)
    {
        _count = 0;


        return _events.AsSpan(0, _count);
    }

    private Errors ExecuteTrade(in IncomingEvent cmd)
    {
        var remaining = cmd.Quantity;
        var limit = cmd.OrderType == OrderType.Limit ? cmd.Price : cmd.OrderSide == OrderSide.Buy ? long.MaxValue : 0;
        ushort tradeIndex = 0;

        while (remaining > 0)
        {
            var executed = _orderBook.Fill(cmd.OrderSide, limit, remaining, out var counterOrderId, out var price);
            if (executed == 0) break;
            remaining -= executed;
            Emit(MatcherEvent.Filled(cmd.OrderId, counterOrderId, price, executed, tradeIndex++));
        }

        if (remaining == 0) return Errors.None;

        if (cmd.OrderType == OrderType.Market)
        {
            Emit(MatcherEvent.Canceled(cmd.OrderId, Reason.NoLiquidity));
            return Errors.None;
        }

        if (cmd.TimeInForce == TimeInForce.Ioc)
        {
            Emit(MatcherEvent.Canceled(cmd.OrderId, Reason.IocRemainder));
            return Errors.None;
        }

        var restingOrder = new RestingOrder(cmd.OrderId, cmd.UserId, cmd.Price, remaining, cmd.OrderSide, -1, -1);
        var result = _orderBook.Apply(in restingOrder, out _);

        return result;
    }

    private void Emit(in MatcherEvent evt)
    {
        _events[_count++] = evt;
    }
}