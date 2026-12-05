using Matcher.Core;
using Matcher.Core.Books;
using Matcher.Core.Enums;
using Xunit;

namespace Matcher.Tests.Books;

public class OrderBookTests
{
    [Fact]
    public void Apply_EmptyBook_SetsHeadAndTailToSlot()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1000);

        var res = book.Apply(in order, out var idx);

        Assert.Equal(Errors.None, res);
        Assert.Equal(new PriceLevel(100, 10, 0, 0), book.Bids[0]);
        Assert.Equal(-1, pool.Get(0).Next);
    }

    [Fact]
    public void Apply_SamePriceTwice_LinksSecondAfterFirst()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);
        var order2 = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1000);

        book.Apply(in order, out _);
        book.Apply(in order2, out _);
        
        Assert.Equal(1, pool.Get(0).Next);
    }

    [Fact]
    public void Apply_SamePriceSeveralOrders_KeepsArrivalOrder()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);
        var order2 = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);
        var order3 = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1000);

        book.Apply(in order, out _);
        book.Apply(in order2, out _);
        book.Apply(in order3, out _);

        Assert.Equal(1, pool.Get(0).Next);
        Assert.Equal(2, pool.Get(1).Next);
    }

    [Fact]
    public void Apply_SamePrice_SumsRemainingIntoLevelQuantity()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);
        var order2 = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);
        
        var pool = new OrderPool();
        var book = new OrderBook(pool, 1000);

        book.Apply(in order, out _);
        book.Apply(in order2, out _);
        
        Assert.Equal(20, book.Bids[0].Quantity);
    }

    [Fact]
    public void Apply_BuyOrder_GoesToBids()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);
        
        var pool = new OrderPool();
        var book = new OrderBook(pool, 1000);

        book.Apply(in order, out _);
        
        Assert.False(book.Bids.IsEmpty);
        Assert.True(book.Asks.IsEmpty);
    }

    [Fact]
    public void Apply_SellOrder_GoesToAsks()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Sell);
        
        var pool = new OrderPool();
        var book = new OrderBook(pool, 1000);

        book.Apply(in order, out _);
        
        Assert.True(book.Bids.IsEmpty);
        Assert.False(book.Asks.IsEmpty);
    }

    [Fact]
    public void Apply_NewPrice_CreatesLevelWithOrder()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Sell);
        
        var pool = new OrderPool();
        var book = new OrderBook(pool, 1000);

        book.Apply(in order, out _);
        
        Assert.Equal(10, book.Asks[0].Quantity);
        Assert.Equal(100, book.Asks[0].Price);
    }

    [Fact]
    public void Apply_DifferentPrices_KeepsSeparateQueues()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);
        var order2 = CreateOrder(price: 101, r: 5, orderSide: OrderSide.Buy);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1000);

        book.Apply(in order, out var slot);
        book.Apply(in order2, out var slot2);

        Assert.Equal(new PriceLevel(100, 10, slot, slot), book.Bids[0]);
        Assert.Equal(new PriceLevel(101, 5, slot2, slot2), book.Bids[1]);
        Assert.Equal(-1, pool.Get(slot).Next);
        Assert.Equal(-1, pool.Get(slot2).Next);
    }

    [Fact]
    public void Apply_Success_ReturnsSlotHoldingOrder()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Sell);
        
        var pool = new OrderPool();
        var book = new OrderBook(pool, 1000);

        book.Apply(in order, out _);
        
        Assert.Equal(order.OrderId, pool.Get(0).OrderId);
    }

    [Fact]
    public void Apply_PoolFull_ReturnsCapacityExceededAndBookUnchanged()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Sell);
        
        var pool = new OrderPool(0);
        var book = new OrderBook(pool, 1000);

        var res = book.Apply(in order, out _);
        
        Assert.Equal(Errors.CapacityExceeded, res);
        Assert.True(book.Asks.IsEmpty);
        Assert.True(book.Bids.IsEmpty);
    }

    [Fact]
    public void Apply_SideFullNewPrice_ReturnsCapacityExceededAndFreesSlot()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Sell);
        var rejected = CreateOrder(price: 101, r: 5, orderSide: OrderSide.Sell);
        var order3 = CreateOrder(price: 100, r: 3, orderSide: OrderSide.Sell);

        var pool = new OrderPool(2);
        var book = new OrderBook(pool, 1);

        book.Apply(in order, out var slot);
        var rejectedRes = book.Apply(in rejected, out var rejectedSlot);
        var res = book.Apply(in order3, out var slot3);

        Assert.Equal(Errors.CapacityExceeded, rejectedRes);
        Assert.Equal(-1, rejectedSlot);
        Assert.Equal(Errors.None, res);
        Assert.Equal(new PriceLevel(100, 13, slot, slot3), book.Asks[0]);
        Assert.Equal(slot3, pool.Get(slot).Next);
    }

    [Fact]
    public void Apply_SideFullExistingPrice_AppendsToLevelQueue()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);
        var order2 = CreateOrder(price: 100, r: 5, orderSide: OrderSide.Buy);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1);

        book.Apply(in order, out var slot);
        var res = book.Apply(in order2, out var slot2);

        Assert.Equal(Errors.None, res);
        Assert.Equal(new PriceLevel(100, 15, slot, slot2), book.Bids[0]);
        Assert.Equal(slot2, pool.Get(slot).Next);
        Assert.Equal(-1, pool.Get(slot2).Next);
    }

    [Fact]
    public void Apply_ThreeOrdersSameLevel_PrevLinksToPreviousTail()
    {
        var order = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Buy);
        var order2 = CreateOrder(price: 100, r: 5, orderSide: OrderSide.Buy);
        var order3 = CreateOrder(price: 100, r: 3, orderSide: OrderSide.Buy);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1);

        book.Apply(in order, out var slot);
        book.Apply(in order2, out var slot2);
        book.Apply(in order3, out var slot3);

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

        book.Apply(in a, out var slotA);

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

        book.Apply(in a, out _);
        book.Apply(in b, out var slotB);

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

        book.Apply(in a, out _);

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

        var resA = book.Apply(in a, out var slotA);
        var resB = book.Apply(in b, out _);

        Assert.Equal(Errors.None, resA);
        Assert.Equal(Errors.CapacityExceeded, resB);

        book.Fill(OrderSide.Buy, 100, 10, out _, out _);

        var resC = book.Apply(in c, out var slotC);

        Assert.Equal(Errors.None, resC);
        Assert.Equal(slotA, slotC);
    }

    [Fact]
    public void Fill_AfterLevelEmptied_NewApplyStartsNewQueue()
    {
        var a = CreateOrder(price: 100, r: 10, orderSide: OrderSide.Sell);
        var b = CreateOrder(price: 100, r: 7, orderSide: OrderSide.Sell);

        var pool = new OrderPool();
        var book = new OrderBook(pool, 1);

        book.Apply(in a, out _);
        book.Fill(OrderSide.Buy, 100, 10, out _, out _);
        book.Apply(in b, out var slotB);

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

        book.Apply(in a, out var slotA);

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

        book.Apply(in order, out var slot);
        book.Apply(in order2, out var slot2);

        var filled = book.Fill(OrderSide.Buy, 100, 10, out _, out _);

        Assert.Equal(10, filled);
        Assert.Equal(slot2, book.Asks[0].Head);
        Assert.Equal(slot2, book.Asks[0].Tail);
        Assert.Equal(-1, pool.Get(slot2).Prev);
    }

    private static RestingOrder CreateOrder(Guid? oId = null, Guid? uId = null, long price = 100, int r = 10,
        OrderSide orderSide = OrderSide.Buy)
    {
        return new RestingOrder(oId ?? Guid.NewGuid(), uId ?? Guid.NewGuid(), price, r, orderSide, -1, -1);
    }
}