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

        var filled = book.Fill(OrderSide.Buy, 100, 4, out var id, out var price);

        Assert.Equal(4, filled);
        Assert.Equal(a.OrderId, id);
        Assert.Equal(100, price);
        Assert.Equal(new PriceLevel(100, 6, slotA, slotA), book.Asks[0]);
        Assert.Equal(6, pool.Get(slotA).Remaining);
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

        var filled = book.Fill(OrderSide.Buy, 100, 10, out var id, out _);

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

        var filled = book.Fill(OrderSide.Buy, 100, 10, out _, out _);

        Assert.Equal(10, filled);
        Assert.True(book.Asks.IsEmpty);
    }

    [Fact]
    public void Fill_HeadFullyFilled_ReturnsSlotToPool()
    {
        var a = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Sell);
        var b = CreateOrder(price: 100, r: 5, orderSide: OrderSide.Sell);
        var c = CreateOrder(price: 100, r: 7, orderSide: OrderSide.Sell);

        var pool = new OrderPool(1);
        var book = new OrderBook(pool, 1);

        var slotA = Rest(pool, book, a);
        var slotB = pool.Rent(in b);

        Assert.Equal(-1, slotB);

        book.Fill(OrderSide.Buy, 100, 10, out _, out _);

        var slotC = Rest(pool, book, c);

        Assert.Equal(slotA, slotC);
    }

    [Fact]
    public void Fill_AfterLevelEmptied_NewLinkStartsNewQueue()
    {
        var a = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Sell);
        var b = CreateOrder(price: 100, r: 7, orderSide: OrderSide.Sell);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1);

        Rest(pool, book, a);
        book.Fill(OrderSide.Buy, 100, 10, out _, out _);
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

        var a = book.Fill(OrderSide.Buy, 100, 10, out var guid, out var price);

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

        var filled = book.Fill(OrderSide.Buy, 100, 10, out var id, out var price);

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

        var filled = book.Fill(OrderSide.Buy, 100, 10, out _, out _);

        Assert.Equal(10, filled);
        Assert.Equal(slot2, book.Asks[0].Head);
        Assert.Equal(slot2, book.Asks[0].Tail);
        Assert.Equal(-1, pool.Get(slot2).Prev);
    }

    private static int Rest(OrderPool pool, OrderBook book, RestingOrder order)
    {
        var slot = pool.Rent(in order);
        var res = book.Link(slot);

        Assert.Equal(Errors.None, res);

        return slot;
    }

    private static RestingOrder CreateOrder(Guid? oId = null, Guid? uId = null, long price = 100, int r = 10,
        OrderSide orderSide = OrderSide.Buy)
    {
        return new RestingOrder(oId ?? Guid.NewGuid(), uId ?? Guid.NewGuid(), price, r, orderSide, 0);
    }
}
