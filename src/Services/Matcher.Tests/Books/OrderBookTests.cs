using Matcher.Core;
using Matcher.Core.Books;
using Matcher.Core.Enums;
using Xunit;

namespace Matcher.Tests.Books;

public class OrderBookTests
{
    [Fact]
    public void Link_EmptyBook_SetsHeadAndTailToSlot()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1000);

        var slot = pool.Rent(in order);
        var res = book.Link(slot);

        Assert.Equal(Errors.None, res);
        Assert.Equal(new PriceLevel(100, 10, 0, 0), book.Bids[0]);
        Assert.Equal(-1, pool.Get(0).Next);
    }

    [Fact]
    public void Link_SamePriceTwice_LinksSecondAfterFirst()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);
        var order2 = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1000);

        Rest(pool, book, order);
        Rest(pool, book, order2);

        Assert.Equal(1, pool.Get(0).Next);
    }

    [Fact]
    public void Link_SamePriceSeveralOrders_KeepsArrivalOrder()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);
        var order2 = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);
        var order3 = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1000);

        Rest(pool, book, order);
        Rest(pool, book, order2);
        Rest(pool, book, order3);

        Assert.Equal(1, pool.Get(0).Next);
        Assert.Equal(2, pool.Get(1).Next);
    }

    [Fact]
    public void Link_SamePrice_SumsRemainingIntoLevelQuantity()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);
        var order2 = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1000);

        Rest(pool, book, order);
        Rest(pool, book, order2);

        Assert.Equal(20, book.Bids[0].Quantity);
    }

    [Fact]
    public void Link_BuyOrder_GoesToBids()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1000);

        Rest(pool, book, order);

        Assert.False(book.Bids.IsEmpty);
        Assert.True(book.Asks.IsEmpty);
    }

    [Fact]
    public void Link_SellOrder_GoesToAsks()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Sell);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1000);

        Rest(pool, book, order);

        Assert.True(book.Bids.IsEmpty);
        Assert.False(book.Asks.IsEmpty);
    }

    [Fact]
    public void Link_NewPrice_CreatesLevelWithOrder()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Sell);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1000);

        Rest(pool, book, order);

        Assert.Equal(10, book.Asks[0].Quantity);
        Assert.Equal(100, book.Asks[0].Price);
    }

    [Fact]
    public void Link_DifferentPrices_KeepsSeparateQueues()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);
        var order2 = CreateOrder(price: 101, r: 5, orderSide: OrderSide.Buy);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1000);

        var slot = Rest(pool, book, order);
        var slot2 = Rest(pool, book, order2);

        Assert.Equal(new PriceLevel(100, 10, slot, slot), book.Bids[0]);
        Assert.Equal(new PriceLevel(101, 5, slot2, slot2), book.Bids[1]);
        Assert.Equal(-1, pool.Get(slot).Next);
        Assert.Equal(-1, pool.Get(slot2).Next);
    }

    [Fact]
    public void Link_SideFullNewPrice_ReturnsCapacityExceededAndBookUnchanged()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Sell);
        var rejected = CreateOrder(price: 101, r: 5, orderSide: OrderSide.Sell);
        var order3 = CreateOrder(price: 100, r: 3, orderSide: OrderSide.Sell);

        var pool = new OrderPool(3);
        var book = new OrderBook(pool, 1);

        var slot = Rest(pool, book, order);
        var rejectedSlot = pool.Rent(in rejected);
        var rejectedRes = book.Link(rejectedSlot);

        Assert.Equal(Errors.CapacityExceeded, rejectedRes);
        Assert.True(pool.IsInUse(rejectedSlot));
        Assert.Equal(1, book.Asks.Count);
        Assert.Equal(new PriceLevel(100, 10, slot, slot), book.Asks[0]);

        var slot3 = Rest(pool, book, order3);

        Assert.Equal(new PriceLevel(100, 13, slot, slot3), book.Asks[0]);
        Assert.Equal(slot3, pool.Get(slot).Next);
    }

    [Fact]
    public void Link_SideFullExistingPrice_AppendsToLevelQueue()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);
        var order2 = CreateOrder(price: 100, r: 5, orderSide: OrderSide.Buy);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1);

        var slot = Rest(pool, book, order);
        var slot2 = Rest(pool, book, order2);

        Assert.Equal(new PriceLevel(100, 15, slot, slot2), book.Bids[0]);
        Assert.Equal(slot2, pool.Get(slot).Next);
        Assert.Equal(-1, pool.Get(slot2).Next);
    }

    [Fact]
    public void Link_ThreeOrdersSameLevel_PrevLinksToPreviousTail()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);
        var order2 = CreateOrder(price: 100, r: 5, orderSide: OrderSide.Buy);
        var order3 = CreateOrder(price: 100, r: 3, orderSide: OrderSide.Buy);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1);

        var slot = Rest(pool, book, order);
        var slot2 = Rest(pool, book, order2);
        var slot3 = Rest(pool, book, order3);

        Assert.Equal(-1, pool.Get(slot).Prev);
        Assert.Equal(slot, pool.Get(slot2).Prev);
        Assert.Equal(slot2, pool.Get(slot3).Prev);
        Assert.Equal(slot3, book.Bids[0].Tail);
    }

    [Fact]
    public void Fill_PartialFill_KeepsHeadAndReducesQuantities()
    {
        var a = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Sell);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1);

        var slotA = Rest(pool, book, a);

        var filled = book.Fill(OrderSide.Buy, 100, 4, out var id, out var price, out var filledMakerSlot);

        Assert.Equal(4, filled);
        Assert.Equal(a.OrderId, id);
        Assert.Equal(100, price);
        Assert.Equal(new PriceLevel(100, 6, slotA, slotA), book.Asks[0]);
        Assert.Equal(6, pool.Get(slotA).Remaining);
        Assert.Equal(-1, filledMakerSlot);
    }

    [Fact]
    public void Fill_HeadFullyFilled_NextBecomesHead()
    {
        var a = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Sell);
        var b = CreateOrder(price: 100, r: 5, orderSide: OrderSide.Sell);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1);

        Rest(pool, book, a);
        var slotB = Rest(pool, book, b);

        var filled = book.Fill(OrderSide.Buy, 100, 10, out var id, out _, out _);

        Assert.Equal(10, filled);
        Assert.Equal(a.OrderId, id);
        Assert.Equal(new PriceLevel(100, 5, slotB, slotB), book.Asks[0]);
    }

    [Fact]
    public void Fill_LastOrderOfLevel_RemovesLevel()
    {
        var a = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Sell);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1);

        Rest(pool, book, a);

        var filled = book.Fill(OrderSide.Buy, 100, 10, out _, out _, out _);

        Assert.Equal(10, filled);
        Assert.True(book.Asks.IsEmpty);
    }

    [Fact]
    public void Fill_HeadFullyFilled_ReportsMakerSlotAndKeepsItRented()
    {
        var a = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Sell);

        var pool = new OrderPool(1);
        var book = new OrderBook(pool, 1);

        var slotA = Rest(pool, book, a);

        book.Fill(OrderSide.Buy, 100, 10, out _, out _, out var filledMakerSlot);

        Assert.Equal(slotA, filledMakerSlot);
        Assert.True(pool.IsInUse(slotA));
    }

    [Fact]
    public void Fill_AfterLevelEmptied_NewLinkStartsNewQueue()
    {
        var a = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Sell);
        var b = CreateOrder(price: 100, r: 7, orderSide: OrderSide.Sell);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1);

        Rest(pool, book, a);
        book.Fill(OrderSide.Buy, 100, 10, out _, out _, out _);
        var slotB = Rest(pool, book, b);

        Assert.Equal(new PriceLevel(100, 7, slotB, slotB), book.Asks[0]);
        Assert.Equal(-1, pool.Get(slotB).Next);
        Assert.Equal(-1, pool.Get(slotB).Prev);
    }

    [Fact]
    public void Fill_EmptySide_ReturnsZero()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 1);

        var a = book.Fill(OrderSide.Buy, 100, 10, out var guid, out var price, out _);

        Assert.Equal(0, a);
        Assert.Equal(Guid.Empty, guid);
        Assert.Equal(-1, price);
    }

    [Fact]
    public void Fill_PriceNotCrossing_ReturnsZeroAndBookUnchanged()
    {
        var a = CreateOrder(price: 101, r: 10, orderSide: OrderSide.Sell);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1);

        var slotA = Rest(pool, book, a);

        var filled = book.Fill(OrderSide.Buy, 100, 10, out var id, out var price, out _);

        Assert.Equal(0, filled);
        Assert.Equal(Guid.Empty, id);
        Assert.Equal(-1, price);
        Assert.Equal(new PriceLevel(101, 10, slotA, slotA), book.Asks[0]);
        Assert.Equal(10, pool.Get(slotA).Remaining);
    }

    [Fact]
    public void Fill_HeadFullyFilled_NewHeadPrevIsNoSlot()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Sell);
        var order2 = CreateOrder(price: 100, r: 5, orderSide: OrderSide.Sell);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1);

        Rest(pool, book, order);
        var slot2 = Rest(pool, book, order2);

        var filled = book.Fill(OrderSide.Buy, 100, 10, out _, out _, out _);

        Assert.Equal(10, filled);
        Assert.Equal(slot2, book.Asks[0].Head);
        Assert.Equal(slot2, book.Asks[0].Tail);
        Assert.Equal(-1, pool.Get(slot2).Prev);
    }

    [Fact]
    public void Unlink_OnlyOrder_RemovesLevel()
    {
        var d = CreateOrder(price: 101, r: 8, orderSide: OrderSide.Sell);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);

        var slotD = Rest(pool, book, d);

        var res = book.Unlink(slotD);

        Assert.Equal(Errors.None, res);
        Assert.True(book.Asks.IsEmpty);
    }

    [Fact]
    public void Unlink_Head_NextBecomesHead()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);

        var (slotA, slotB, slotC) = RestThreeSells(pool, book);

        book.Unlink(slotA);

        Assert.Equal(slotB, book.Asks[0].Head);
        Assert.Equal(slotC, book.Asks[0].Tail);
        Assert.Equal(-1, pool.Get(slotB).Prev);
    }

    [Fact]
    public void Unlink_Tail_PrevBecomesTail()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);

        var (slotA, slotB, slotC) = RestThreeSells(pool, book);

        book.Unlink(slotC);

        Assert.Equal(slotA, book.Asks[0].Head);
        Assert.Equal(slotB, book.Asks[0].Tail);
        Assert.Equal(-1, pool.Get(slotB).Next);
    }

    [Fact]
    public void Unlink_Middle_LinksNeighbours()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);

        var (slotA, slotB, slotC) = RestThreeSells(pool, book);

        book.Unlink(slotB);

        Assert.Equal(slotC, pool.Get(slotA).Next);
        Assert.Equal(slotA, pool.Get(slotC).Prev);
        Assert.Equal(slotA, book.Asks[0].Head);
        Assert.Equal(slotC, book.Asks[0].Tail);
    }

    [Fact]
    public void Unlink_ReducesLevelQuantity()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);

        var (_, slotB, _) = RestThreeSells(pool, book);

        book.Unlink(slotB);

        Assert.Equal(11, book.Asks[0].Quantity);
    }

    [Fact]
    public void Unlink_LastOrderOfMiddleLevel_OtherLevelsKeepOrder()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);

        var slot100 = Rest(pool, book, CreateOrder(price: 100, r: 5, orderSide: OrderSide.Sell));
        var slot101 = Rest(pool, book, CreateOrder(price: 101, r: 4, orderSide: OrderSide.Sell));
        var slot102 = Rest(pool, book, CreateOrder(price: 102, r: 6, orderSide: OrderSide.Sell));

        book.Unlink(slot101);

        Assert.Equal(2, book.Asks.Count);
        Assert.Equal(new PriceLevel(102, 6, slot102, slot102), book.Asks[0]);
        Assert.Equal(new PriceLevel(100, 5, slot100, slot100), book.Asks[1]);
    }

    [Fact]
    public void Unlink_BuyOrder_LeavesAsksUntouched()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);

        var buySlot = Rest(pool, book, CreateOrder(price: 99, r: 3, orderSide: OrderSide.Buy));
        var sellSlot = Rest(pool, book, CreateOrder(price: 100, r: 7, orderSide: OrderSide.Sell));
        var before = book.Asks[0];

        book.Unlink(buySlot);

        Assert.True(book.Bids.IsEmpty);
        Assert.Equal(before, book.Asks[0]);
        Assert.Equal(new PriceLevel(100, 7, sellSlot, sellSlot), book.Asks[0]);
    }

    [Fact]
    public void Unlink_KeepsSlotRented()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);

        var slot = Rest(pool, book, CreateOrder(price: 100, r: 5, orderSide: OrderSide.Sell));

        book.Unlink(slot);

        Assert.True(pool.IsInUse(slot));
    }

    private static (int A, int B, int C) RestThreeSells(OrderPool pool, OrderBook book)
    {
        var slotA = Rest(pool, book, CreateOrder(price: 100, r: 5, orderSide: OrderSide.Sell));
        var slotB = Rest(pool, book, CreateOrder(price: 100, r: 4, orderSide: OrderSide.Sell));
        var slotC = Rest(pool, book, CreateOrder(price: 100, r: 6, orderSide: OrderSide.Sell));

        return (slotA, slotB, slotC);
    }

    [Fact]
    public void PeekBest_OppositeSideEmpty_ReturnsMinusOne()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);

        Rest(pool, book, CreateOrder(price: 99, r: 5, orderSide: OrderSide.Buy));

        Assert.Equal(-1, book.PeekBest(OrderSide.Buy, 100));
    }

    [Fact]
    public void PeekBest_BuyTaker_ReturnsBestAskHeadNotBid()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);

        Rest(pool, book, CreateOrder(price: 99, r: 5, orderSide: OrderSide.Buy));
        var askSlot = Rest(pool, book, CreateOrder(price: 100, r: 5, orderSide: OrderSide.Sell));

        Assert.Equal(askSlot, book.PeekBest(OrderSide.Buy, 100));
    }

    [Fact]
    public void PeekBest_SellTaker_ReturnsBestBidHeadNotAsk()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);

        var bidSlot = Rest(pool, book, CreateOrder(price: 99, r: 5, orderSide: OrderSide.Buy));
        Rest(pool, book, CreateOrder(price: 100, r: 5, orderSide: OrderSide.Sell));

        Assert.Equal(bidSlot, book.PeekBest(OrderSide.Sell, 99));
    }

    [Fact]
    public void PeekBest_PriceDoesNotCross_ReturnsMinusOne()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);

        Rest(pool, book, CreateOrder(price: 101, r: 5, orderSide: OrderSide.Sell));
        Rest(pool, book, CreateOrder(price: 98, r: 5, orderSide: OrderSide.Buy));

        Assert.Equal(-1, book.PeekBest(OrderSide.Buy, 100));
        Assert.Equal(-1, book.PeekBest(OrderSide.Sell, 99));
    }

    [Fact]
    public void PeekBest_PriceEqualsLimit_ReturnsHead()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);

        var slot = Rest(pool, book, CreateOrder(price: 100, r: 5, orderSide: OrderSide.Sell));

        Assert.Equal(slot, book.PeekBest(OrderSide.Buy, 100));
    }

    [Fact]
    public void PeekBest_SeveralOrdersOnBestLevel_ReturnsOldest()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);

        var slotA = Rest(pool, book, CreateOrder(price: 100, r: 5, orderSide: OrderSide.Sell));
        Rest(pool, book, CreateOrder(price: 100, r: 4, orderSide: OrderSide.Sell));
        Rest(pool, book, CreateOrder(price: 101, r: 3, orderSide: OrderSide.Sell));

        Assert.Equal(slotA, book.PeekBest(OrderSide.Buy, 101));
    }

    [Fact]
    public void PeekBest_MarketLimit_ReturnsHead()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);

        var askSlot = Rest(pool, book, CreateOrder(price: 100, r: 5, orderSide: OrderSide.Sell));
        var bidSlot = Rest(pool, book, CreateOrder(price: 99, r: 5, orderSide: OrderSide.Buy));

        Assert.Equal(askSlot, book.PeekBest(OrderSide.Buy, long.MaxValue));
        Assert.Equal(bidSlot, book.PeekBest(OrderSide.Sell, 0));
    }

    [Fact]
    public void PeekBest_DoesNotChangeBook()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);

        var slotA = Rest(pool, book, CreateOrder(price: 100, r: 5, orderSide: OrderSide.Sell));
        Rest(pool, book, CreateOrder(price: 100, r: 4, orderSide: OrderSide.Sell));
        Rest(pool, book, CreateOrder(price: 99, r: 3, orderSide: OrderSide.Buy));

        var asksBefore = book.Asks[0];
        var bidsBefore = book.Bids[0];
        var asksCount = book.Asks.Count;
        var bidsCount = book.Bids.Count;

        var first = book.PeekBest(OrderSide.Buy, 100);
        var second = book.PeekBest(OrderSide.Buy, 100);

        Assert.Equal(slotA, first);
        Assert.Equal(slotA, second);
        Assert.Equal(asksBefore, book.Asks[0]);
        Assert.Equal(bidsBefore, book.Bids[0]);
        Assert.Equal(asksCount, book.Asks.Count);
        Assert.Equal(bidsCount, book.Bids.Count);
    }

    [Fact]
    public void CanFill_OwnOrderSkippedEnoughFromOthers_ReturnsTrue()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        RestBaseAsks(pool, book, a, b, c);

        Assert.True(book.CanFill(OrderSide.Buy, 101, 7, a));
    }

    [Fact]
    public void CanFill_EnoughOnlyWithOwnOrders_ReturnsFalse()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        RestBaseAsks(pool, book, a, b, c);

        Assert.False(book.CanFill(OrderSide.Buy, 101, 8, a));
    }

    [Fact]
    public void CanFill_LiquidityBeyondLimit_ReturnsFalse()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        RestBaseAsks(pool, book, a, b, c);

        Assert.False(book.CanFill(OrderSide.Buy, 100, 5, a));
    }

    [Fact]
    public void CanFill_OwnOrderBeyondLimit_DoesNotMatter()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        RestBaseAsks(pool, book, a, b, c);

        Assert.True(book.CanFill(OrderSide.Buy, 100, 9, b));
    }

    [Fact]
    public void CanFill_LevelQuantityEnoughButPartOwn_ReturnsFalse()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        RestBaseAsks(pool, book, a, b, c);

        Assert.Equal(9, book.Asks[1].Quantity);
        Assert.Equal(100, book.Asks[1].Price);
        Assert.False(book.CanFill(OrderSide.Buy, 100, 9, c));
    }

    [Fact]
    public void CanFill_SellTaker_WalksBids()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);
        var (a, b, d) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        Rest(pool, book, CreateOrder(uId: a, price: 99, r: 5, orderSide: OrderSide.Buy));
        Rest(pool, book, CreateOrder(uId: d, price: 99, r: 4, orderSide: OrderSide.Buy));
        Rest(pool, book, CreateOrder(uId: b, price: 98, r: 3, orderSide: OrderSide.Buy));

        Assert.True(book.CanFill(OrderSide.Sell, 98, 7, a));
        Assert.False(book.CanFill(OrderSide.Sell, 99, 5, a));
    }

    [Fact]
    public void CanFill_DoesNotChangeBook()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        RestBaseAsks(pool, book, a, b, c);

        var slots = Enumerable.Range(0, 4).ToArray();
        var levelsBefore = new[] { book.Asks[0], book.Asks[1] };
        var ordersBefore = slots.Select(s => (pool.Get(s).Remaining, pool.Get(s).Next, pool.Get(s).Prev)).ToArray();

        Assert.True(book.CanFill(OrderSide.Buy, 101, 7, a));
        Assert.False(book.CanFill(OrderSide.Buy, 101, 8, a));
        Assert.False(book.CanFill(OrderSide.Buy, 100, 5, a));
        Assert.True(book.CanFill(OrderSide.Buy, 100, 9, b));

        Assert.Equal(2, book.Asks.Count);
        Assert.Equal(levelsBefore[0], book.Asks[0]);
        Assert.Equal(levelsBefore[1], book.Asks[1]);
        Assert.Equal(ordersBefore,
            slots.Select(s => (pool.Get(s).Remaining, pool.Get(s).Next, pool.Get(s).Prev)).ToArray());
    }

    [Fact]
    public void CanFill_TotalAboveIntMax_ReturnsTrue()
    {
        var pool = new OrderPool();
        var book = new OrderBook(pool, 10);
        Rest(pool, book, CreateOrder(price: 100, r: 1_500_000_000, orderSide: OrderSide.Sell));
        Rest(pool, book, CreateOrder(price: 101, r: 1_500_000_000, orderSide: OrderSide.Sell));

        Assert.True(book.CanFill(OrderSide.Buy, 101, 2_000_000_000, Guid.NewGuid()));
    }

    [Fact]
    public void WriteTo_ThenReadFrom_RestoresBothSides()
    {
        var pool = new OrderPool();
        var source = CreateSnapshotBook(pool, bids: [97, 98, 99], asks: [101]);
        var buffer = new byte[source.SnapshotSize];
        var written = source.WriteTo(buffer);
        var target = new OrderBook(pool, 10);

        Assert.Equal(Errors.None, target.ReadFrom(buffer, out var read));

        Assert.Equal(written, read);
        Assert.Equal(source.MaxLevels, target.MaxLevels);
        AssertSameLevels(source, target);
    }

    [Fact]
    public void ReadFrom_ExactlyWrittenBytes_Succeeds()
    {
        var pool = new OrderPool();
        var source = CreateSnapshotBook(pool, bids: [98, 99], asks: [101, 102, 103]);
        var buffer = new byte[source.SnapshotSize];
        var written = source.WriteTo(buffer);
        var target = new OrderBook(pool, 10);

        Assert.Equal(Errors.None, target.ReadFrom(buffer.AsSpan(0, written), out var read));

        Assert.Equal(written, read);
        AssertSameLevels(source, target);
    }

    [Fact]
    public void ReadFrom_TwoBooksInOneBuffer_RestoresBoth()
    {
        var pool = new OrderPool();
        var first = CreateSnapshotBook(pool, bids: [97, 98, 99], asks: [101]);
        var second = CreateSnapshotBook(pool, bids: [50], asks: [60, 61]);
        var buffer = new byte[first.SnapshotSize + second.SnapshotSize];
        var firstWritten = first.WriteTo(buffer);
        var secondWritten = second.WriteTo(buffer.AsSpan(firstWritten));
        var firstTarget = new OrderBook(pool, 10);
        var secondTarget = new OrderBook(pool, 10);

        Assert.Equal(Errors.None, firstTarget.ReadFrom(buffer, out var firstRead));
        Assert.Equal(Errors.None, secondTarget.ReadFrom(buffer.AsSpan(firstRead), out var secondRead));

        Assert.Equal(firstWritten, firstRead);
        Assert.Equal(secondWritten, secondRead);
        AssertSameLevels(first, firstTarget);
        AssertSameLevels(second, secondTarget);
    }

    [Fact]
    public void ReadFrom_TruncatedAsks_ReturnsError()
    {
        var pool = new OrderPool();
        var source = CreateSnapshotBook(pool, bids: [99], asks: [101, 102]);
        var buffer = new byte[source.SnapshotSize];
        var written = source.WriteTo(buffer);
        var target = new OrderBook(pool, 10);

        Assert.Equal(Errors.InvalidOperation, target.ReadFrom(buffer.AsSpan(0, written - 1), out var read));

        Assert.Equal(0, read);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(20)]
    public void ReadFrom_DifferentMaxLevels_ReturnsError(int targetMaxLevels)
    {
        var pool = new OrderPool();
        var source = CreateSnapshotBook(pool, bids: [99], asks: [101, 102]);
        var target = new OrderBook(pool, targetMaxLevels);
        var buffer = new byte[Math.Max(source.SnapshotSize, target.SnapshotSize)];
        source.WriteTo(buffer);

        Assert.Equal(Errors.InvalidOperation, target.ReadFrom(buffer, out var read));

        Assert.Equal(0, read);
        Assert.Equal(targetMaxLevels, target.MaxLevels);
        Assert.True(target.Bids.IsEmpty);
        Assert.True(target.Asks.IsEmpty);
    }

    private static OrderBook CreateSnapshotBook(OrderPool pool, long[] bids, long[] asks)
    {
        var book = new OrderBook(pool, 10);
        foreach (var price in bids)
            Rest(pool, book, CreateOrder(price: price, r: 5, orderSide: OrderSide.Buy));
        foreach (var price in asks)
            Rest(pool, book, CreateOrder(price: price, r: 7, orderSide: OrderSide.Sell));

        return book;
    }

    private static void AssertSameLevels(OrderBook expected, OrderBook actual)
    {
        Assert.Equal(Levels(expected.Bids), Levels(actual.Bids));
        Assert.Equal(Levels(expected.Asks), Levels(actual.Asks));
    }

    private static PriceLevel[] Levels(BookSide side)
    {
        return Enumerable.Range(0, side.Count).Select(i => side[i]).ToArray();
    }

    private static (int M, int N, int X, int S) RestBaseAsks(OrderPool pool, OrderBook book, Guid a, Guid b, Guid c)
    {
        var m = Rest(pool, book, CreateOrder(uId: a, price: 100, r: 5, orderSide: OrderSide.Sell));
        var n = Rest(pool, book, CreateOrder(uId: c, price: 100, r: 4, orderSide: OrderSide.Sell));
        var x = Rest(pool, book, CreateOrder(uId: b, price: 101, r: 3, orderSide: OrderSide.Sell));
        var s = Rest(pool, book, CreateOrder(uId: a, price: 101, r: 2, orderSide: OrderSide.Sell));

        return (m, n, x, s);
    }

    private static int Rest(OrderPool pool, OrderBook book, RestingOrder order)
    {
        var slot = pool.Rent(in order);
        var res = book.Link(slot);

        Assert.Equal(Errors.None, res);

        return slot;
    }

    private static RestingOrder CreateOrder(Guid? oId = null, Guid? uId = null, long price = 100, int r = 10,
        OrderSide orderSide = OrderSide.Buy, TimeInForce timeInForce = TimeInForce.Gtc)
    {
        return new RestingOrder(oId ?? Guid.NewGuid(), uId ?? Guid.NewGuid(), price, r, orderSide, 0, timeInForce);
    }
}