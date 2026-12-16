using Matcher.Core;
using Matcher.Core.Commands;
using Matcher.Core.Enums;
using Matcher.Core.Events;
using Xunit;

namespace Matcher.Tests;

public class MatchingEngineTests
{
    private const int MaxInstruments = 2;

    [Theory]
    [InlineData(MaxInstruments)]
    [InlineData(MaxInstruments + 5)]
    [InlineData(-1)]
    public void Process_UnknownStockIndex_RejectsUnknownInstrument(int stock)
    {
        var cmd = Limit(OrderSide.Buy, 100, 10, stock: stock);

        Assert.Equal([MatcherEvent.Rejected(cmd.OrderId, Reason.UnknownInstrument)], Run(CreateEngine(), cmd));
    }

    [Fact]
    public void Process_ZeroQuantity_RejectsInvalidQuantity()
    {
        var cmd = Limit(OrderSide.Buy, 100, 0);

        Assert.Equal([MatcherEvent.Rejected(cmd.OrderId, Reason.InvalidQuantity)], Run(CreateEngine(), cmd));
    }

    [Fact]
    public void Process_LimitZeroPrice_RejectsInvalidPrice()
    {
        var cmd = Limit(OrderSide.Buy, 0, 10);

        Assert.Equal([MatcherEvent.Rejected(cmd.OrderId, Reason.InvalidPrice)], Run(CreateEngine(), cmd));
    }

    [Theory]
    [InlineData(TimeInForce.Gtc)]
    [InlineData(TimeInForce.Day)]
    public void Process_MarketWithRestingTimeInForce_RejectsInvalidTimeInForce(TimeInForce tif)
    {
        var cmd = Market(OrderSide.Buy, 10, tif);

        Assert.Equal([MatcherEvent.Rejected(cmd.OrderId, Reason.InvalidTimeInForce)], Run(CreateEngine(), cmd));
    }

    [Fact]
    public void Process_LimitNoLiquidity_EmitsAcceptedAndRests()
    {
        var engine = CreateEngine();
        var buy = Limit(OrderSide.Buy, 100, 10);

        Assert.Equal([MatcherEvent.Accepted(buy.OrderId)], Run(engine, buy));
        Assert.Equal([(100L, 10, buy.OrderId)], Bids(engine));
    }

    [Fact]
    public void Process_LimitBuySweepsTwoAskLevels_FillsAtMakerPricesWithTradeIndexes()
    {
        var engine = CreateEngine();
        var maker1 = Seed(engine, OrderSide.Sell, 100, 5);
        var maker2 = Seed(engine, OrderSide.Sell, 101, 5);
        var taker = Limit(OrderSide.Buy, 105, 10);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, maker1.OrderId, 100, 5, 0),
             MatcherEvent.Filled(taker.OrderId, maker2.OrderId, 101, 5, 1)], events);
        Assert.Empty(Asks(engine));
        Assert.Empty(Bids(engine));
    }

    [Fact]
    public void Process_LimitSellSweepsTwoBidLevels_FillsFromHighestBidDownwards()
    {
        var engine = CreateEngine();
        var maker1 = Seed(engine, OrderSide.Buy, 100, 5);
        var maker2 = Seed(engine, OrderSide.Buy, 101, 5);
        var taker = Limit(OrderSide.Sell, 99, 10);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, maker2.OrderId, 101, 5, 0),
             MatcherEvent.Filled(taker.OrderId, maker1.OrderId, 100, 5, 1)], events);
        Assert.Empty(Asks(engine));
        Assert.Empty(Bids(engine));
    }

    [Fact]
    public void Process_LimitPartiallyFilled_RestsRemainderAtLimitPrice()
    {
        var engine = CreateEngine();
        var maker = Seed(engine, OrderSide.Sell, 100, 10);
        var taker = Limit(OrderSide.Buy, 101, 15);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, maker.OrderId, 100, 10, 0)],
            events);
        Assert.Equal([(101L, 5, taker.OrderId)], Bids(engine));
    }

    [Fact]
    public void Process_LimitBeyondBestAsks_StopsAtLimitPriceAndRestsRemainder()
    {
        var engine = CreateEngine();
        var ask101 = Seed(engine, OrderSide.Sell, 101, 5);
        var ask105 = Seed(engine, OrderSide.Sell, 105, 5);
        var taker = Limit(OrderSide.Buy, 102, 8);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, ask101.OrderId, 101, 5, 0)],
            events);
        Assert.Equal([(102L, 3, taker.OrderId)], Bids(engine));
        Assert.Equal([(105L, 5, ask105.OrderId)], Asks(engine));
    }

    [Fact]
    public void Process_IocPartiallyFilled_CancelsRemainderAndDoesNotRest()
    {
        var engine = CreateEngine();
        var maker = Seed(engine, OrderSide.Sell, 100, 3);
        var taker = Limit(OrderSide.Buy, 100, 5, TimeInForce.Ioc);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, maker.OrderId, 100, 3, 0),
             MatcherEvent.Canceled(taker.OrderId, Reason.IocRemainder)], events);
        Assert.Empty(Bids(engine));
    }

    [Fact]
    public void Process_MarketIntoEmptyBook_CancelsNoLiquidity()
    {
        var cmd = Market(OrderSide.Buy, 10);

        var events = Run(CreateEngine(), cmd);

        Assert.Equal([MatcherEvent.Accepted(cmd.OrderId), MatcherEvent.Canceled(cmd.OrderId, Reason.NoLiquidity)],
            events);
    }

    [Fact]
    public void Process_MarketBuyPartiallyFilled_FillsThenCancelsNoLiquidity()
    {
        var engine = CreateEngine();
        var maker = Seed(engine, OrderSide.Sell, 100, 3);
        var taker = Market(OrderSide.Buy, 5);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, maker.OrderId, 100, 3, 0),
             MatcherEvent.Canceled(taker.OrderId, Reason.NoLiquidity)], events);
    }

    [Fact]
    public void Process_PoolFullNoTradePossible_RejectsCapacityExceeded()
    {
        var engine = CreateEngine(poolCapacity: 1);
        Seed(engine, OrderSide.Sell, 100, 1);
        var cmd = Limit(OrderSide.Buy, 99, 1);

        Assert.Equal([MatcherEvent.Rejected(cmd.OrderId, Reason.CapacityExceeded)], Run(engine, cmd));
    }

    [Fact]
    public void Process_RemainderNeedsNewLevelWhenSideFull_CancelsCapacityExceeded()
    {
        var engine = CreateEngine(maxLevels: 2);
        var bid98 = Seed(engine, OrderSide.Buy, 98, 5);
        var bid99 = Seed(engine, OrderSide.Buy, 99, 5);
        var ask = Seed(engine, OrderSide.Sell, 100, 5);
        var taker = Limit(OrderSide.Buy, 100, 10);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, ask.OrderId, 100, 5, 0),
             MatcherEvent.Canceled(taker.OrderId, Reason.CapacityExceeded)], events);
        Assert.Equal([(99L, 5, bid99.OrderId), (98L, 5, bid98.OrderId)], Bids(engine));
    }

    [Fact]
    public void Process_PoolFullTradeFreesSlot_RestsRemainder()
    {
        var engine = CreateEngine(poolCapacity: 1);
        var maker = Seed(engine, OrderSide.Sell, 100, 10);
        var taker = Limit(OrderSide.Buy, 100, 15);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, maker.OrderId, 100, 10, 0)],
            events);
        Assert.Equal([(100L, 5, taker.OrderId)], Bids(engine));
    }

    [Fact]
    public void Process_RemainderSideFull_FreesSlotForNextOrder()
    {
        var engine = CreateEngine(poolCapacity: 3, maxLevels: 2);
        Seed(engine, OrderSide.Buy, 98, 5);
        Seed(engine, OrderSide.Buy, 99, 5);
        var ask = Seed(engine, OrderSide.Sell, 100, 5);
        var taker = Limit(OrderSide.Buy, 100, 10);
        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, ask.OrderId, 100, 5, 0),
             MatcherEvent.Canceled(taker.OrderId, Reason.CapacityExceeded)], Run(engine, taker));
        var next = Limit(OrderSide.Sell, 101, 5);

        var events = Run(engine, next);

        Assert.Equal([MatcherEvent.Accepted(next.OrderId)], events);
        Assert.Equal([(101L, 5, next.OrderId)], Asks(engine));
    }

    [Fact]
    public void Process_DuplicateOfRestingOrder_RejectsDuplicateOrderId()
    {
        var engine = CreateEngine();
        var a = Seed(engine, OrderSide.Buy, 99, 5);
        var duplicate = Limit(OrderSide.Buy, 98, 3, id: a.OrderId);

        Assert.Equal([MatcherEvent.Rejected(a.OrderId, Reason.DuplicateOrderId)], Run(engine, duplicate));
        Assert.Equal([(99L, 5, a.OrderId)], Bids(engine));
    }

    [Fact]
    public void Process_DuplicateThatWouldCross_RejectsWithoutTrades()
    {
        var engine = CreateEngine();
        var maker = Seed(engine, OrderSide.Sell, 100, 5);
        var a = Seed(engine, OrderSide.Buy, 99, 5);
        var duplicate = Limit(OrderSide.Buy, 100, 5, id: a.OrderId);

        Assert.Equal([MatcherEvent.Rejected(a.OrderId, Reason.DuplicateOrderId)], Run(engine, duplicate));
        Assert.Equal([(100L, 5, maker.OrderId)], Asks(engine));
        Assert.Equal([(99L, 5, a.OrderId)], Bids(engine));
    }

    [Fact]
    public void Process_DuplicateOfPartiallyFilledMaker_RejectsDuplicateOrderId()
    {
        var engine = CreateEngine();
        var a = Seed(engine, OrderSide.Sell, 100, 10);
        var taker = Limit(OrderSide.Buy, 100, 4);
        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, a.OrderId, 100, 4, 0)],
            Run(engine, taker));
        var duplicate = Limit(OrderSide.Sell, 101, 1, id: a.OrderId);

        Assert.Equal([MatcherEvent.Rejected(a.OrderId, Reason.DuplicateOrderId)], Run(engine, duplicate));
        Assert.Equal([(100L, 6, a.OrderId)], Asks(engine));
    }

    [Fact]
    public void Process_DuplicateWithInvalidPrice_RejectsDuplicateOrderId()
    {
        var engine = CreateEngine();
        var a = Seed(engine, OrderSide.Buy, 99, 5);
        var duplicate = Limit(OrderSide.Buy, 0, 5, id: a.OrderId);

        Assert.Equal([MatcherEvent.Rejected(a.OrderId, Reason.DuplicateOrderId)], Run(engine, duplicate));
    }

    [Fact]
    public void Process_IdOfFullyFilledMaker_AcceptedAgain()
    {
        var engine = CreateEngine();
        var a = Seed(engine, OrderSide.Sell, 100, 5);
        var taker = Limit(OrderSide.Buy, 100, 5);
        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, a.OrderId, 100, 5, 0)],
            Run(engine, taker));
        var again = Limit(OrderSide.Buy, 99, 5, id: a.OrderId);

        Assert.Equal([MatcherEvent.Accepted(a.OrderId)], Run(engine, again));
        Assert.Equal([(99L, 5, a.OrderId)], Bids(engine));
    }

    [Fact]
    public void Process_IdOfRemainderThatDidNotRest_AcceptedAgain()
    {
        var engine = CreateEngine();
        var ioc = Limit(OrderSide.Buy, 100, 5, TimeInForce.Ioc);
        Assert.Equal(
            [MatcherEvent.Accepted(ioc.OrderId), MatcherEvent.Canceled(ioc.OrderId, Reason.IocRemainder)],
            Run(engine, ioc));
        var again = Limit(OrderSide.Buy, 99, 5, id: ioc.OrderId);

        Assert.Equal([MatcherEvent.Accepted(ioc.OrderId)], Run(engine, again));
        Assert.Equal([(99L, 5, ioc.OrderId)], Bids(engine));
    }

    [Fact]
    public void Process_CalledTwice_SecondSpanContainsOnlySecondCommandEvents()
    {
        var engine = CreateEngine();
        var first = Limit(OrderSide.Buy, 100, 10);
        var second = Limit(OrderSide.Sell, 100, 10);

        var firstEvents = Run(engine, first);
        var secondEvents = Run(engine, second);

        Assert.Equal([MatcherEvent.Accepted(first.OrderId)], firstEvents);
        Assert.Equal(
            [MatcherEvent.Accepted(second.OrderId), MatcherEvent.Filled(second.OrderId, first.OrderId, 100, 10, 0)],
            secondEvents);
    }

    [Fact]
    public void Process_FokLimitEnoughLiquidity_FillsFullyAndDoesNotRest()
    {
        var engine = CreateEngine();
        var maker1 = Seed(engine, OrderSide.Sell, 100, 5);
        var maker2 = Seed(engine, OrderSide.Sell, 101, 5);
        var taker = Limit(OrderSide.Buy, 101, 8, TimeInForce.Fok);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, maker1.OrderId, 100, 5, 0),
             MatcherEvent.Filled(taker.OrderId, maker2.OrderId, 101, 3, 1)], events);
        Assert.Empty(Bids(engine));
        Assert.Equal([(101L, 2, maker2.OrderId)], Asks(engine));
    }

    [Fact]
    public void Process_FokLimitNotEnoughLiquidity_RejectsAndLeavesBookUnchanged()
    {
        var engine = CreateEngine();
        var maker1 = Seed(engine, OrderSide.Sell, 100, 5);
        var maker2 = Seed(engine, OrderSide.Sell, 101, 5);
        var taker = Limit(OrderSide.Buy, 101, 11, TimeInForce.Fok);

        Assert.Equal([MatcherEvent.Rejected(taker.OrderId, Reason.FokNotFilled)], Run(engine, taker));
        Assert.Equal([(100L, 5, maker1.OrderId), (101L, 5, maker2.OrderId)], Asks(engine));
    }

    [Fact]
    public void Process_FokLimitLiquidityPartlyBeyondLimit_RejectsAndLeavesBookUnchanged()
    {
        var engine = CreateEngine();
        var maker1 = Seed(engine, OrderSide.Sell, 100, 5);
        var maker2 = Seed(engine, OrderSide.Sell, 105, 10);
        var taker = Limit(OrderSide.Buy, 101, 10, TimeInForce.Fok);

        Assert.Equal([MatcherEvent.Rejected(taker.OrderId, Reason.FokNotFilled)], Run(engine, taker));
        Assert.Equal([(100L, 5, maker1.OrderId), (105L, 10, maker2.OrderId)], Asks(engine));
    }

    [Fact]
    public void Process_FokMarketBuyEnoughLiquidity_FillsFully()
    {
        var engine = CreateEngine();
        var maker1 = Seed(engine, OrderSide.Sell, 100, 5);
        var maker2 = Seed(engine, OrderSide.Sell, 500, 5);
        var taker = Market(OrderSide.Buy, 10, TimeInForce.Fok);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, maker1.OrderId, 100, 5, 0),
             MatcherEvent.Filled(taker.OrderId, maker2.OrderId, 500, 5, 1)], events);
        Assert.Empty(Asks(engine));
    }

    [Fact]
    public void Process_FokMarketSellEnoughLiquidity_FillsFully()
    {
        var engine = CreateEngine();
        var maker1 = Seed(engine, OrderSide.Buy, 100, 5);
        var maker2 = Seed(engine, OrderSide.Buy, 1, 5);
        var taker = Market(OrderSide.Sell, 10, TimeInForce.Fok);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, maker1.OrderId, 100, 5, 0),
             MatcherEvent.Filled(taker.OrderId, maker2.OrderId, 1, 5, 1)], events);
        Assert.Empty(Bids(engine));
    }

    [Fact]
    public void Process_FokLargerThanWholeSide_RejectsFokNotFilled()
    {
        var engine = CreateEngine();
        var maker = Seed(engine, OrderSide.Sell, 100, 5);
        var taker = Limit(OrderSide.Buy, 100, 1000, TimeInForce.Fok);

        Assert.Equal([MatcherEvent.Rejected(taker.OrderId, Reason.FokNotFilled)], Run(engine, taker));
        Assert.Equal([(100L, 5, maker.OrderId)], Asks(engine));
    }

    [Fact]
    public void Process_CancelUnknownId_RejectsNotFound()
    {
        var cmd = Cancel();

        Assert.Equal([MatcherEvent.CancelRejected(cmd.OrderId, Reason.NotFound)], Run(CreateEngine(), cmd));
    }

    [Fact]
    public void Process_CancelRestingOrder_CanceledAndRemovedFromBook()
    {
        var engine = CreateEngine();
        var a = Seed(engine, OrderSide.Buy, 99, 5);

        Assert.Equal([MatcherEvent.Canceled(a.OrderId, Reason.UserRequested)], Run(engine, Cancel(a.OrderId)));
        Assert.Empty(Bids(engine));
    }

    [Fact]
    public void Process_CancelPartiallyFilledOrder_CancelsRemainder()
    {
        var engine = CreateEngine();
        var a = Seed(engine, OrderSide.Sell, 100, 10);
        var taker = Limit(OrderSide.Buy, 100, 4);
        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, a.OrderId, 100, 4, 0)],
            Run(engine, taker));

        Assert.Equal([MatcherEvent.Canceled(a.OrderId, Reason.UserRequested)], Run(engine, Cancel(a.OrderId)));
        Assert.Empty(Asks(engine));
    }

    [Fact]
    public void Process_CancelFullyFilledOrder_RejectsNotFound()
    {
        var engine = CreateEngine();
        var a = Seed(engine, OrderSide.Sell, 100, 5);
        var taker = Limit(OrderSide.Buy, 100, 5);
        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, a.OrderId, 100, 5, 0)],
            Run(engine, taker));

        Assert.Equal([MatcherEvent.CancelRejected(a.OrderId, Reason.NotFound)], Run(engine, Cancel(a.OrderId)));
    }

    [Fact]
    public void Process_CancelTwice_SecondRejectsNotFound()
    {
        var engine = CreateEngine();
        var a = Seed(engine, OrderSide.Buy, 99, 5);
        Assert.Equal([MatcherEvent.Canceled(a.OrderId, Reason.UserRequested)], Run(engine, Cancel(a.OrderId)));

        Assert.Equal([MatcherEvent.CancelRejected(a.OrderId, Reason.NotFound)], Run(engine, Cancel(a.OrderId)));
    }

    [Fact]
    public void Process_CancelThenPlaceSameId_Accepted()
    {
        var engine = CreateEngine();
        var a = Seed(engine, OrderSide.Buy, 99, 5);
        Assert.Equal([MatcherEvent.Canceled(a.OrderId, Reason.UserRequested)], Run(engine, Cancel(a.OrderId)));
        var again = Limit(OrderSide.Buy, 98, 3, id: a.OrderId);

        Assert.Equal([MatcherEvent.Accepted(a.OrderId)], Run(engine, again));
        Assert.Equal([(98L, 3, a.OrderId)], Bids(engine));
    }

    [Fact]
    public void Process_CancelFreesSlotForNextOrder()
    {
        var engine = CreateEngine(poolCapacity: 1);
        var a = Seed(engine, OrderSide.Buy, 99, 5);
        Assert.Equal([MatcherEvent.Canceled(a.OrderId, Reason.UserRequested)], Run(engine, Cancel(a.OrderId)));

        var next = Seed(engine, OrderSide.Buy, 98, 5);

        Assert.Equal([(98L, 5, next.OrderId)], Bids(engine));
    }

    [Fact]
    public void Process_CancelMiddleOfQueue_TimePriorityKept()
    {
        var engine = CreateEngine();
        var a = Seed(engine, OrderSide.Sell, 100, 5);
        var b = Seed(engine, OrderSide.Sell, 100, 4);
        var c = Seed(engine, OrderSide.Sell, 100, 6);
        Assert.Equal([MatcherEvent.Canceled(b.OrderId, Reason.UserRequested)], Run(engine, Cancel(b.OrderId)));
        var taker = Limit(OrderSide.Buy, 100, 11);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, a.OrderId, 100, 5, 0),
             MatcherEvent.Filled(taker.OrderId, c.OrderId, 100, 6, 1)], events);
    }

    [Fact]
    public void Process_OwnOrderAtHead_CancelsItAndFillsNext()
    {
        var engine = CreateEngine();
        var a = Guid.NewGuid();
        var m = Seed(engine, OrderSide.Sell, 100, 5, user: a);
        var n = Seed(engine, OrderSide.Sell, 100, 4);
        var taker = Limit(OrderSide.Buy, 100, 6, user: a);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Canceled(m.OrderId, Reason.SelfTrade),
             MatcherEvent.Filled(taker.OrderId, n.OrderId, 100, 4, 0)], events);
        Assert.Empty(Asks(engine));
        Assert.Equal([(100L, 2, taker.OrderId)], Bids(engine));
    }

    [Fact]
    public void Process_OwnOrderBehindOther_FillsOtherThenCancelsOwn()
    {
        var engine = CreateEngine();
        var a = Guid.NewGuid();
        var n = Seed(engine, OrderSide.Sell, 100, 4);
        var m = Seed(engine, OrderSide.Sell, 100, 5, user: a);
        var taker = Limit(OrderSide.Buy, 100, 6, user: a);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, n.OrderId, 100, 4, 0),
             MatcherEvent.Canceled(m.OrderId, Reason.SelfTrade)], events);
        Assert.Empty(Asks(engine));
        Assert.Equal([(100L, 2, taker.OrderId)], Bids(engine));
    }

    [Fact]
    public void Process_OwnOnlyOrderOnLevel_RemovesLevelAndFillsNextLevel()
    {
        var engine = CreateEngine();
        var a = Guid.NewGuid();
        var m = Seed(engine, OrderSide.Sell, 100, 5, user: a);
        var x = Seed(engine, OrderSide.Sell, 101, 3);
        var taker = Limit(OrderSide.Buy, 101, 3, user: a);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Canceled(m.OrderId, Reason.SelfTrade),
             MatcherEvent.Filled(taker.OrderId, x.OrderId, 101, 3, 0)], events);
        Assert.Empty(Asks(engine));
        Assert.Empty(Bids(engine));
    }

    [Fact]
    public void Process_OnlyOwnOrdersCross_CancelsAllAndRestsRemainder()
    {
        var engine = CreateEngine();
        var a = Guid.NewGuid();
        var m1 = Seed(engine, OrderSide.Sell, 100, 2, user: a);
        var m2 = Seed(engine, OrderSide.Sell, 100, 3, user: a);
        var taker = Limit(OrderSide.Buy, 100, 5, user: a);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Canceled(m1.OrderId, Reason.SelfTrade),
             MatcherEvent.Canceled(m2.OrderId, Reason.SelfTrade)], events);
        Assert.Empty(Asks(engine));
        Assert.Equal([(100L, 5, taker.OrderId)], Bids(engine));
    }

    [Fact]
    public void Process_IocAgainstOwnOrder_CancelsOwnThenIocRemainder()
    {
        var engine = CreateEngine();
        var a = Guid.NewGuid();
        var m = Seed(engine, OrderSide.Sell, 100, 5, user: a);
        var taker = Limit(OrderSide.Buy, 100, 5, TimeInForce.Ioc, user: a);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Canceled(m.OrderId, Reason.SelfTrade),
             MatcherEvent.Canceled(taker.OrderId, Reason.IocRemainder)], events);
        Assert.Empty(Asks(engine));
        Assert.Empty(Bids(engine));
    }

    [Fact]
    public void Process_MarketAgainstOnlyOwn_CancelsOwnThenNoLiquidity()
    {
        var engine = CreateEngine();
        var a = Guid.NewGuid();
        var m = Seed(engine, OrderSide.Sell, 100, 5, user: a);
        var taker = Market(OrderSide.Buy, 5, user: a);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Canceled(m.OrderId, Reason.SelfTrade),
             MatcherEvent.Canceled(taker.OrderId, Reason.NoLiquidity)], events);
    }

    [Fact]
    public void Process_FokNeedsOwnLiquidity_RejectsAndKeepsOwnOrder()
    {
        var engine = CreateEngine();
        var a = Guid.NewGuid();
        var m = Seed(engine, OrderSide.Sell, 100, 5, user: a);
        var n = Seed(engine, OrderSide.Sell, 100, 4);
        var taker = Limit(OrderSide.Buy, 100, 6, TimeInForce.Fok, user: a);

        Assert.Equal([MatcherEvent.Rejected(taker.OrderId, Reason.FokNotFilled)], Run(engine, taker));
        Assert.Equal([(100L, 5, m.OrderId), (100L, 4, n.OrderId)], Asks(engine));
    }

    [Fact]
    public void Process_FokEnoughWithoutOwn_CancelsOwnAndFills()
    {
        var engine = CreateEngine();
        var a = Guid.NewGuid();
        var m = Seed(engine, OrderSide.Sell, 100, 5, user: a);
        var n = Seed(engine, OrderSide.Sell, 100, 4);
        var taker = Limit(OrderSide.Buy, 100, 4, TimeInForce.Fok, user: a);

        var events = Run(engine, taker);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Canceled(m.OrderId, Reason.SelfTrade),
             MatcherEvent.Filled(taker.OrderId, n.OrderId, 100, 4, 0)], events);
        Assert.Empty(Asks(engine));
        Assert.Empty(Bids(engine));
    }

    [Fact]
    public void Process_SelfTradeCancel_FreesSlotForRemainder()
    {
        var engine = CreateEngine(poolCapacity: 1);
        var a = Guid.NewGuid();
        var m = Seed(engine, OrderSide.Sell, 100, 5, user: a);
        var taker = Limit(OrderSide.Buy, 100, 5, user: a);

        var events = Run(engine, taker);

        Assert.Equal([MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Canceled(m.OrderId, Reason.SelfTrade)],
            events);
        Assert.Equal([(100L, 5, taker.OrderId)], Bids(engine));
    }

    [Fact]
    public void Process_SelfTradeCanceledMaker_CancelRejectsNotFound()
    {
        var engine = CreateEngine();
        var a = Guid.NewGuid();
        var m = Seed(engine, OrderSide.Sell, 100, 5, user: a);
        var taker = Limit(OrderSide.Buy, 100, 5, user: a);
        Assert.Equal([MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Canceled(m.OrderId, Reason.SelfTrade)],
            Run(engine, taker));

        Assert.Equal([MatcherEvent.CancelRejected(m.OrderId, Reason.NotFound)], Run(engine, Cancel(m.OrderId)));
    }

    [Fact]
    public void Process_CancelOrderOfOtherStock_CancelsFromItsOwnBook()
    {
        var engine = CreateEngine();
        var other = Seed(engine, OrderSide.Sell, 100, 5);
        var target = Limit(OrderSide.Sell, 100, 5, stock: 1);
        Assert.Equal([MatcherEvent.Accepted(target.OrderId)], Run(engine, target));

        Assert.Equal([MatcherEvent.Canceled(target.OrderId, Reason.UserRequested)], Run(engine, Cancel(target.OrderId)));

        Assert.Empty(Asks(engine, stock: 1));
        Assert.Equal([(100L, 5, other.OrderId)], Asks(engine));
    }

    [Fact]
    public void Process_OwnOrderInOtherStock_NotCanceledBySelfTrade()
    {
        var engine = CreateEngine();
        var user = Guid.NewGuid();
        var own = Limit(OrderSide.Sell, 100, 5, stock: 1, user: user);
        Assert.Equal([MatcherEvent.Accepted(own.OrderId)], Run(engine, own));
        var maker = Seed(engine, OrderSide.Sell, 100, 5);
        var taker = Limit(OrderSide.Buy, 100, 5, user: user);

        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, maker.OrderId, 100, 5, 0)],
            Run(engine, taker));
        Assert.Equal([(100L, 5, own.OrderId)], Asks(engine, stock: 1));
    }

    [Fact]
    public void AddInstrument_ReturnsNextFreeIndex()
    {
        var engine = CreateEngine();

        Assert.Equal(2, engine.AddInstrument(10));
        Assert.Equal(3, engine.AddInstrument(10));
    }

    [Fact]
    public void AddInstrument_NewInstrumentAcceptsAndMatchesOrders()
    {
        var engine = CreateEngine();
        var idx = engine.AddInstrument(10);
        var sell = Limit(OrderSide.Sell, 100, 5, stock: idx);
        var buy = Limit(OrderSide.Buy, 100, 5, stock: idx);

        Assert.Equal([MatcherEvent.Accepted(sell.OrderId)], Run(engine, sell));
        Assert.Equal(
            [MatcherEvent.Accepted(buy.OrderId), MatcherEvent.Filled(buy.OrderId, sell.OrderId, 100, 5, 0)],
            Run(engine, buy));
    }

    [Fact]
    public void CloseInstrument_PlaceRejectsTradingClosed()
    {
        var engine = CreateEngine();
        var cmd = Limit(OrderSide.Buy, 100, 5);

        Assert.Equal(0, engine.CloseInstrument(0, out _));
        Assert.Equal([MatcherEvent.Rejected(cmd.OrderId, Reason.TradingClosed)], Run(engine, cmd));
    }

    [Fact]
    public void CloseInstrument_CancelStillAllowed()
    {
        var engine = CreateEngine();
        var a = Seed(engine, OrderSide.Buy, 99, 5);
        Assert.Equal(0, engine.CloseInstrument(0, out _));

        Assert.Equal([MatcherEvent.Canceled(a.OrderId, Reason.UserRequested)], Run(engine, Cancel(a.OrderId)));
    }

    [Fact]
    public void CloseInstrument_GtcOrders_StayInBook()
    {
        var engine = CreateEngine();
        var a = Seed(engine, OrderSide.Sell, 100, 5);
        var b = Seed(engine, OrderSide.Sell, 101, 3);
        Assert.Equal(0, engine.CloseInstrument(0, out _));

        Assert.Equal([MatcherEvent.Canceled(a.OrderId, Reason.UserRequested)], Run(engine, Cancel(a.OrderId)));
        Assert.Equal([MatcherEvent.Canceled(b.OrderId, Reason.UserRequested)], Run(engine, Cancel(b.OrderId)));
    }

    [Fact]
    public void CloseInstrument_OtherInstrumentKeepsTrading()
    {
        var engine = CreateEngine();
        Assert.Equal(0, engine.CloseInstrument(0, out _));
        var sell = Limit(OrderSide.Sell, 100, 5, stock: 1);

        Assert.Equal([MatcherEvent.Accepted(sell.OrderId)], Run(engine, sell));
        Assert.Equal([(100L, 5, sell.OrderId)], Asks(engine, stock: 1));
    }

    [Fact]
    public void CloseInstrument_IndexNotYetAdded_DoesNotAffectLaterAdd()
    {
        var engine = CreateEngine();

        Assert.Equal(-1, engine.CloseInstrument(2, out _));
        Assert.Equal(2, engine.AddInstrument(10));
        var buy = Limit(OrderSide.Buy, 100, 5, stock: 2);
        Assert.Equal([MatcherEvent.Accepted(buy.OrderId)], Run(engine, buy));
    }

    [Fact]
    public void CloseInstrument_IndexOutOfRange_ReturnsMinusOne()
    {
        var engine = CreateEngine();

        Assert.Equal(-1, engine.CloseInstrument(1000, out _));
        Assert.Equal(-1, engine.CloseInstrument(uint.MaxValue, out _));
        var buy = Limit(OrderSide.Buy, 100, 5);
        Assert.Equal([MatcherEvent.Accepted(buy.OrderId)], Run(engine, buy));
    }

    [Fact]
    public void CloseInstrument_UnknownIndex_EmitsNothing()
    {
        var engine = CreateEngine();

        Assert.Equal(-1, engine.CloseInstrument(1000, out var events));
        Assert.Equal(0, events.Length);
    }

    [Fact]
    public void CloseInstrument_EmptyBook_EmitsNothing()
    {
        Assert.Empty(Close(CreateEngine()));
    }

    [Fact]
    public void CloseInstrument_OnlyGtcOrders_EmitsNothing()
    {
        var engine = CreateEngine();
        Seed(engine, OrderSide.Buy, 99, 5);
        Seed(engine, OrderSide.Sell, 101, 5);

        Assert.Empty(Close(engine));
    }

    [Fact]
    public void CloseInstrument_DayOrders_ExpiresBidsThenAsksBestPriceFirst()
    {
        var engine = CreateEngine();
        var ask102 = Seed(engine, OrderSide.Sell, 102, 5, tif: TimeInForce.Day);
        var bid98 = Seed(engine, OrderSide.Buy, 98, 5, tif: TimeInForce.Day);
        var ask101 = Seed(engine, OrderSide.Sell, 101, 5, tif: TimeInForce.Day);
        var bid99 = Seed(engine, OrderSide.Buy, 99, 5, tif: TimeInForce.Day);

        Assert.Equal(
            [MatcherEvent.Expired(bid99.OrderId), MatcherEvent.Expired(bid98.OrderId),
             MatcherEvent.Expired(ask101.OrderId), MatcherEvent.Expired(ask102.OrderId)], Close(engine));
        Open(engine);
        Assert.Empty(Bids(engine));
        Assert.Empty(Asks(engine));
    }

    [Fact]
    public void CloseInstrument_SameLevelDayOrders_ExpiresInQueueOrder()
    {
        var engine = CreateEngine();
        var a = Seed(engine, OrderSide.Sell, 100, 5, tif: TimeInForce.Day);
        var b = Seed(engine, OrderSide.Sell, 100, 3, tif: TimeInForce.Day);
        var c = Seed(engine, OrderSide.Sell, 100, 2, tif: TimeInForce.Day);

        Assert.Equal(
            [MatcherEvent.Expired(a.OrderId), MatcherEvent.Expired(b.OrderId), MatcherEvent.Expired(c.OrderId)],
            Close(engine));
    }

    [Fact]
    public void CloseInstrument_MixedQueue_KeepsGtcLinkedInTimeOrder()
    {
        var engine = CreateEngine();
        var d1 = Seed(engine, OrderSide.Sell, 100, 5, tif: TimeInForce.Day);
        var g1 = Seed(engine, OrderSide.Sell, 100, 4);
        var d2 = Seed(engine, OrderSide.Sell, 100, 3, tif: TimeInForce.Day);
        var g2 = Seed(engine, OrderSide.Sell, 100, 2);

        Assert.Equal([MatcherEvent.Expired(d1.OrderId), MatcherEvent.Expired(d2.OrderId)], Close(engine));
        Open(engine);
        Assert.Equal([(100L, 4, g1.OrderId), (100L, 2, g2.OrderId)], Asks(engine));
    }

    [Fact]
    public void CloseInstrument_AdjacentDayOnlyLevels_RemovesEachAndKeepsGtcLevel()
    {
        var engine = CreateEngine();
        var d100 = Seed(engine, OrderSide.Buy, 100, 5, tif: TimeInForce.Day);
        var d99 = Seed(engine, OrderSide.Buy, 99, 5, tif: TimeInForce.Day);
        var g98 = Seed(engine, OrderSide.Buy, 98, 5);
        var d97 = Seed(engine, OrderSide.Buy, 97, 5, tif: TimeInForce.Day);

        Assert.Equal(
            [MatcherEvent.Expired(d100.OrderId), MatcherEvent.Expired(d99.OrderId), MatcherEvent.Expired(d97.OrderId)],
            Close(engine));
        Open(engine);
        Assert.Equal([(98L, 5, g98.OrderId)], Bids(engine));
    }

    [Fact]
    public void CloseInstrument_PartiallyFilledDayOrder_Expires()
    {
        var engine = CreateEngine();
        var a = Seed(engine, OrderSide.Sell, 100, 10, tif: TimeInForce.Day);
        var taker = Limit(OrderSide.Buy, 100, 4);
        Assert.Equal(
            [MatcherEvent.Accepted(taker.OrderId), MatcherEvent.Filled(taker.OrderId, a.OrderId, 100, 4, 0)],
            Run(engine, taker));

        Assert.Equal([MatcherEvent.Expired(a.OrderId)], Close(engine));
    }

    [Fact]
    public void CloseInstrument_ExpiredOrder_CancelRejectsNotFound()
    {
        var engine = CreateEngine();
        var a = Seed(engine, OrderSide.Buy, 99, 5, tif: TimeInForce.Day);
        Close(engine);

        Assert.Equal([MatcherEvent.CancelRejected(a.OrderId, Reason.NotFound)], Run(engine, Cancel(a.OrderId)));
    }

    [Fact]
    public void CloseInstrument_ExpiredOrder_SameIdAcceptedAgain()
    {
        var engine = CreateEngine();
        var a = Seed(engine, OrderSide.Buy, 99, 5, tif: TimeInForce.Day);
        Close(engine);
        Open(engine);
        var again = Limit(OrderSide.Buy, 99, 5, id: a.OrderId);

        Assert.Equal([MatcherEvent.Accepted(a.OrderId)], Run(engine, again));
    }

    [Fact]
    public void CloseInstrument_DayOrders_FreesSlots()
    {
        var engine = CreateEngine(poolCapacity: 2);
        Seed(engine, OrderSide.Buy, 99, 5, tif: TimeInForce.Day);
        Seed(engine, OrderSide.Sell, 101, 5, tif: TimeInForce.Day);
        Close(engine);
        Open(engine);

        Seed(engine, OrderSide.Buy, 98, 5);
        Seed(engine, OrderSide.Sell, 102, 5);
    }

    [Fact]
    public void CloseInstrument_Twice_SecondEmitsNothing()
    {
        var engine = CreateEngine();
        var a = Seed(engine, OrderSide.Buy, 99, 5, tif: TimeInForce.Day);
        var g = Seed(engine, OrderSide.Buy, 98, 5);

        Assert.Equal([MatcherEvent.Expired(a.OrderId)], Close(engine));
        Assert.Empty(Close(engine));
        Open(engine);
        Assert.Equal([(98L, 5, g.OrderId)], Bids(engine));
    }

    [Fact]
    public void CloseInstrument_DayOrderOfOtherInstrument_StaysInBook()
    {
        var engine = CreateEngine();
        var other = Limit(OrderSide.Sell, 100, 5, TimeInForce.Day, stock: 1);
        Assert.Equal([MatcherEvent.Accepted(other.OrderId)], Run(engine, other));

        Assert.Empty(Close(engine));
        Assert.Equal([(100L, 5, other.OrderId)], Asks(engine, stock: 1));
    }

    [Fact]
    public void OpenInstrument_AfterClose_AcceptsPlace()
    {
        var engine = CreateEngine();
        Close(engine);
        Open(engine);
        var buy = Limit(OrderSide.Buy, 100, 5);

        Assert.Equal([MatcherEvent.Accepted(buy.OrderId)], Run(engine, buy));
    }

    [Fact]
    public void OpenInstrument_IndexNotYetAdded_ReturnsMinusOne()
    {
        Assert.Equal(-1, CreateEngine().OpenInstrument(2));
    }

    private static MatcherEvent[] Close(MatchingEngine engine, uint stock = 0)
    {
        Assert.Equal(0, engine.CloseInstrument(stock, out var events));
        return events.ToArray();
    }

    private static void Open(MatchingEngine engine, uint stock = 0) =>
        Assert.Equal(0, engine.OpenInstrument(stock));

    private static MatchingEngine CreateEngine(int poolCapacity = 100, int maxLevels = 100) =>
        new MatchingEngine(poolCapacity: poolCapacity, maxLevels: maxLevels, maxInstruments: MaxInstruments);

    private static IncomingEvent Limit(OrderSide side, long price, int quantity,
        TimeInForce tif = TimeInForce.Gtc, int stock = 0, Guid? id = null, Guid? user = null)
    {
        return new IncomingEvent(id ?? Guid.NewGuid(), user ?? Guid.NewGuid(), 0, price, stock, quantity, OrderType.Limit, side,
            tif, IncomingEventKind.PlaceOrderRequest);
    }

    private static IncomingEvent Market(OrderSide side, int quantity, TimeInForce tif = TimeInForce.Ioc,
        int stock = 0, Guid? user = null)
    {
        return new IncomingEvent(Guid.NewGuid(), user ?? Guid.NewGuid(), 0, 0, stock, quantity, OrderType.Market, side,
            tif, IncomingEventKind.PlaceOrderRequest);
    }

    private static IncomingEvent Cancel(Guid? id = null)
    {
        return new IncomingEvent(id ?? Guid.NewGuid(), Guid.NewGuid(), 0, 0, 0, 0, OrderType.Limit, OrderSide.Buy,
            TimeInForce.Gtc, IncomingEventKind.CancelRequest);
    }

    private static MatcherEvent[] Run(MatchingEngine engine, in IncomingEvent cmd) =>
        engine.Process(cmd).ToArray();

    private static IncomingEvent Seed(MatchingEngine engine, OrderSide side, long price, int quantity,
        Guid? user = null, TimeInForce tif = TimeInForce.Gtc)
    {
        var cmd = Limit(side, price, quantity, tif, user: user);
        Assert.Equal([MatcherEvent.Accepted(cmd.OrderId)], Run(engine, cmd));
        return cmd;
    }

    private static (long Price, int Quantity, Guid Maker)[] Asks(MatchingEngine engine, int stock = 0) =>
        Sweep(engine, OrderSide.Buy, stock);

    private static (long Price, int Quantity, Guid Maker)[] Bids(MatchingEngine engine, int stock = 0) =>
        Sweep(engine, OrderSide.Sell, stock);

    private static (long Price, int Quantity, Guid Maker)[] Sweep(MatchingEngine engine, OrderSide side, int stock)
    {
        var cmd = Market(side, int.MaxValue / 2, stock: stock);
        var events = Run(engine, cmd);

        Assert.Equal(MatcherEvent.Accepted(cmd.OrderId), events[0]);
        Assert.Equal(MatcherEvent.Canceled(cmd.OrderId, Reason.NoLiquidity), events[^1]);
        var fills = events[1..^1];
        Assert.All(fills, e => Assert.Equal(EventKind.Filled, e.EventKind));
        return fills.Select(e => (e.Price, e.Quantity, e.CounterOrderId)).ToArray();
    }
}
