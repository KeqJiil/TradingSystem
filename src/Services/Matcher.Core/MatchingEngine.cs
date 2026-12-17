using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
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
    private readonly OrderBook[] _books;
    private readonly byte[] _closedBooks;
    private int _availableBookIndex;
    private readonly IndexOrder _indexOrder;
    private readonly int[] _dayBuffer;

    public MatchingEngine(int poolCapacity = 10000, int maxLevels = 10000, int maxInstruments = 100,
        int[]? maxLevelsByStock = null)
    {
        _events = new MatcherEvent[poolCapacity + 2];
        _pool = new OrderPool(poolCapacity);
        _books = new OrderBook[maxInstruments +
                               10]; // if new stock is added during runtime we will have extra space for it
        _dayBuffer = new int[poolCapacity];
        _availableBookIndex = maxInstruments;
        _indexOrder = new IndexOrder(poolCapacity);
        _closedBooks = new byte[_books.Length];
        for (var i = 0; i < maxInstruments; i++)
            _books[i] = new OrderBook(_pool, maxLevelsByStock is not null ? maxLevelsByStock[i] : maxLevels);
    }

    public ReadOnlySpan<MatcherEvent> Process(in IncomingEvent cmd)
    {
        _count = 0;

        var result = cmd.IncomingEventKind switch
        {
            IncomingEventKind.PlaceOrderRequest => PlaceOrder(cmd),
            IncomingEventKind.CancelRequest => CancelOrder(cmd),
            _ => FailFast.Fatal<Errors>(
                $"Unknown IncomingEventKind: {(int)cmd.IncomingEventKind} ({cmd.IncomingEventKind}), cmd={cmd.OrderId}")
        };

        return _events.AsSpan(0, _count);
    }

    private Errors CancelOrder(in IncomingEvent cmd)
    {
        var slot = _indexOrder.Get(cmd.OrderId);
        if (slot == -1)
        {
            Emit(MatcherEvent.CancelRejected(cmd.OrderId, Reason.NotFound));
            return Errors.None;
        }

        CancelResting(_books[_pool.Get(slot).StockIndex], slot);
        Emit(MatcherEvent.Canceled(cmd.OrderId, Reason.UserRequested));

        return Errors.None;
    }

    private Errors PlaceOrder(in IncomingEvent cmd)
    {
        if (_indexOrder.Get(cmd.OrderId) != -1)
        {
            Emit(MatcherEvent.Rejected(cmd.OrderId, Reason.DuplicateOrderId));
            return Errors.None;
        }

        if ((uint)cmd.StockIndex >= (uint)_availableBookIndex)
        {
            Emit(MatcherEvent.Rejected(cmd.OrderId, Reason.UnknownInstrument));
            return Errors.None;
        }

        if (_closedBooks[cmd.StockIndex] != 0)
        {
            Emit(MatcherEvent.Rejected(cmd.OrderId, Reason.TradingClosed));
            return Errors.None;
        }

        if (cmd.Price <= 0 && cmd.OrderType == OrderType.Limit)
        {
            Emit(MatcherEvent.Rejected(cmd.OrderId, Reason.InvalidPrice));
            return Errors.None;
        }

        if (cmd.Quantity <= 0)
        {
            Emit(MatcherEvent.Rejected(cmd.OrderId, Reason.InvalidQuantity));
            return Errors.None;
        }

        if (cmd.OrderType == OrderType.Market && cmd.TimeInForce is TimeInForce.Day or TimeInForce.Gtc)
        {
            Emit(MatcherEvent.Rejected(cmd.OrderId, Reason.InvalidTimeInForce));
            return Errors.None;
        }

        var book = _books[cmd.StockIndex];

        var limit = cmd.OrderType == OrderType.Limit ? cmd.Price : cmd.OrderSide == OrderSide.Buy ? long.MaxValue : 0;

        if (cmd.TimeInForce == TimeInForce.Fok && !book.CanFill(cmd.OrderSide, limit, cmd.Quantity, cmd.UserId))
        {
            Emit(MatcherEvent.Rejected(cmd.OrderId, Reason.FokNotFilled));
            return Errors.None;
        }

        Emit(MatcherEvent.Accepted(cmd.OrderId));

        var result = ExecuteTrade(cmd, book);

        if (result == Errors.CapacityExceeded && _count == 1)
        {
            _count = 0;
            Emit(MatcherEvent.Rejected(cmd.OrderId, Reason.CapacityExceeded));
        }
        else if (result == Errors.CapacityExceeded)
        {
            Emit(MatcherEvent.Canceled(cmd.OrderId, Reason.CapacityExceeded));
        }

        return result;
    }

    private Errors ExecuteTrade(in IncomingEvent cmd, OrderBook book)
    {
        var remaining = cmd.Quantity;
        var limit = cmd.OrderType == OrderType.Limit ? cmd.Price : cmd.OrderSide == OrderSide.Buy ? long.MaxValue : 0;
        var tradeIndex = 0;

        while (remaining > 0)
        {
            var slot = book.PeekBest(cmd.OrderSide, limit);
            if (slot == -1) break;

            ref readonly var maker = ref _pool.Get(slot);
            if (maker.UserId == cmd.UserId)
            {
                var makerId = maker.OrderId;
                CancelResting(book, slot);
                Emit(MatcherEvent.Canceled(makerId, Reason.SelfTrade));
                continue;
            }

            var executed = book
                .Fill(cmd.OrderSide, limit, remaining, out var counterOrderId, out var price, out var oldIdx);
            if (oldIdx != -1)
            {
                var removeRes = _indexOrder.Remove(counterOrderId);
                if (removeRes == -1) FailFast.Fatal("Existing order can't be found in indexOrder!");
                _pool.Return(ref oldIdx);
            }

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

        var restingOrder =
            new RestingOrder(cmd.OrderId, cmd.UserId, cmd.Price, remaining, cmd.OrderSide, cmd.StockIndex,
                cmd.TimeInForce);

        var idx = _pool.Rent(in restingOrder);
        if (idx == -1) return Errors.CapacityExceeded;

        var result = book.Link(idx);
        if (result != Errors.None)
        {
            _pool.Return(ref idx);
            return result;
        }

        var res = _indexOrder.Set(cmd.OrderId, idx);
        if (res == -1) FailFast.Fatal("Duplicate order in indexOrder in main branch!");

        return result;
    }

    public int AddInstrument(int maxStockLevel)
    {
        if (_availableBookIndex == _books.Length) FailFast.Fatal("Extra instrument slots has ran out!");

        _books[_availableBookIndex++] = new OrderBook(_pool, maxStockLevel);

        return _availableBookIndex - 1;
    }

    public int CloseInstrument(uint pos, out ReadOnlySpan<MatcherEvent> events)
    {
        _count = 0;
        
        events = new ReadOnlySpan<MatcherEvent>();
        if (pos >= _availableBookIndex) return -1;

        var book = _books[pos];
        var collectBidsRes = book.CollectDay(_dayBuffer, book.Bids);
        var collectAsksRes = book.CollectDay(_dayBuffer, book.Asks, collectBidsRes);

        for (var i = 0; i < collectAsksRes; i++)
        {
            var slot = _dayBuffer[i];
            var orderId = _pool.Get(slot).OrderId;
            CancelResting(book, slot);
            Emit(MatcherEvent.Expired(orderId));
        }

        events = _events.AsSpan(0, _count);

        _closedBooks[pos] = 1;
        return 0;
    }

    public int OpenInstrument(uint pos)
    {
        if (pos >= _availableBookIndex) return -1;

        _closedBooks[pos] = 0;
        return 0;
    }

    private void Emit(in MatcherEvent evt)
    {
        _events[_count++] = evt;
    }

    private void CancelResting(OrderBook book, int slot)
    {
        var orderId = _pool.Get(slot).OrderId;
        book.Unlink(slot);
        if (_indexOrder.Remove(orderId) == -1) FailFast.Fatal("Corrupted state in matcher during cancellation");
        _pool.Return(ref slot);
    }
}

internal static class FailFast
{
    [DoesNotReturn]
    public static TErrors Fatal<TErrors>(string message) where TErrors : struct
    {
        Environment.FailFast(message);
        throw new UnreachableException();
    }

    [DoesNotReturn]
    public static void Fatal(string message)
    {
        Environment.FailFast(message);
        throw new UnreachableException();
    }
}