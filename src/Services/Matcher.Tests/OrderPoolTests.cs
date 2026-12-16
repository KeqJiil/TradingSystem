using Matcher.Core;
using Matcher.Core.Books;
using Matcher.Core.Enums;
using Xunit;

namespace Matcher.Tests;

public class OrderPoolTests
{
    [Fact]
    public void Rent_EmptyPool_StoresOrderInReturnedSlot()
    {
        var orderPool = new OrderPool();
        var order = new RestingOrder(Guid.NewGuid(), Guid.NewGuid(), 100, 10, OrderSide.Buy, 0, TimeInForce.Gtc);

        var idx = orderPool.Rent(order);
        
        ref var rentedOrder = ref orderPool.Get(idx);

        Assert.Equal(order, rentedOrder);
    }

    [Fact]
    public void Rent_SeveralOrders_ReturnsDistinctSlots()
    {
        var orderPool = new OrderPool();
        var order = new RestingOrder(Guid.NewGuid(), Guid.NewGuid(), 100, 10, OrderSide.Buy, 0, TimeInForce.Gtc);
        var order2 = new RestingOrder(Guid.NewGuid(), Guid.NewGuid(), 200, 20, OrderSide.Sell, 0, TimeInForce.Gtc);

        var idx1 = orderPool.Rent(order);
        var idx2 = orderPool.Rent(order2);
        
        Assert.NotEqual(idx1, idx2);
    }

    [Fact]
    public void Rent_PoolFull_ReturnsMinusOne()
    {
        var capacity = 10;
        var orderPool = new OrderPool(capacity);
        for (int i = 0; i < capacity; i++)
        {
            var order = new RestingOrder(Guid.NewGuid(), Guid.NewGuid(), 100, 10, OrderSide.Buy, 0, TimeInForce.Gtc);
            orderPool.Rent(order);
        }

        var extraOrder = new RestingOrder(Guid.NewGuid(), Guid.NewGuid(), 200, 20, OrderSide.Sell, 0, TimeInForce.Gtc);
        var idx = orderPool.Rent(extraOrder);

        Assert.Equal(-1, idx);
    }

    [Fact]
    public void Rent_PoolFullAfterReturn_ReusesReturnedSlot()
    {
        var capacity = 10;
        var orderPool = new OrderPool(capacity);
        for (int i = 0; i < capacity; i++)
        {
            var order = new RestingOrder(Guid.NewGuid(), Guid.NewGuid(), 100, 10, OrderSide.Buy, 0, TimeInForce.Gtc);
            orderPool.Rent(order);
        }

        int idxToReturn = 5;
        orderPool.Return(ref idxToReturn);

        var newOrder = new RestingOrder(Guid.NewGuid(), Guid.NewGuid(), 200, 20, OrderSide.Sell, 0, TimeInForce.Gtc);
        var idx = orderPool.Rent(newOrder);

        Assert.Equal(5, idx);
    }

    [Fact]
    public void Rent_AfterReturn_DoesNotAffectOtherOrders()
    {
        var orderPool = new OrderPool();
        var order1 = new RestingOrder(Guid.NewGuid(), Guid.NewGuid(), 100, 10, OrderSide.Buy, 0, TimeInForce.Gtc);
        var order2 = new RestingOrder(Guid.NewGuid(), Guid.NewGuid(), 200, 20, OrderSide.Sell, 0, TimeInForce.Gtc);

        var idx1 = orderPool.Rent(order1);
        var idx2 = orderPool.Rent(order2);

        orderPool.Return(ref idx1);

        ref var remainingOrder = ref orderPool.Get(idx2);

        Assert.Equal(order2, remainingOrder);
    }

    [Fact]
    public void Return_InvalidSlot_ReturnsError()
    {
        var orderPool = new OrderPool();
        var order = new RestingOrder(Guid.NewGuid(), Guid.NewGuid(), 100, 10, OrderSide.Buy, 0, TimeInForce.Gtc);

        var idx = orderPool.Rent(order);
        int invalidIdx = idx + 1;

        var result = orderPool.Return(ref invalidIdx);

        Assert.Equal(-1, result);
    }

    [Fact]
    public void Rent_NewSlot_MarksInUse()
    {
        var orderPool = new OrderPool();
        var order = new RestingOrder(Guid.NewGuid(), Guid.NewGuid(), 100, 10, OrderSide.Buy, 0, TimeInForce.Gtc);

        var slot = orderPool.Rent(order);

        Assert.True(orderPool.IsInUse(slot));
        Assert.False(orderPool.IsInUse(slot + 1));
    }

    [Fact]
    public void Return_UsedSlot_ClearsInUse()
    {
        var orderPool = new OrderPool();
        var order = new RestingOrder(Guid.NewGuid(), Guid.NewGuid(), 100, 10, OrderSide.Buy, 0, TimeInForce.Gtc);
        var slot = orderPool.Rent(order);
        var slotToReturn = slot;

        orderPool.Return(ref slotToReturn);

        Assert.False(orderPool.IsInUse(slot));
    }

    [Fact]
    public void Rent_ReusedSlot_MarksInUse()
    {
        var orderPool = new OrderPool(2);
        var order1 = new RestingOrder(Guid.NewGuid(), Guid.NewGuid(), 100, 10, OrderSide.Buy, 0, TimeInForce.Gtc);
        var order2 = new RestingOrder(Guid.NewGuid(), Guid.NewGuid(), 200, 20, OrderSide.Sell, 0, TimeInForce.Gtc);
        var slot1 = orderPool.Rent(order1);
        var slot2 = orderPool.Rent(order2);
        var slotToReturn = slot1;
        orderPool.Return(ref slotToReturn);

        var newOrder = new RestingOrder(Guid.NewGuid(), Guid.NewGuid(), 300, 30, OrderSide.Buy, 0, TimeInForce.Gtc);
        var reusedSlot = orderPool.Rent(newOrder);

        Assert.Equal(slot1, reusedSlot);
        Assert.True(orderPool.IsInUse(slot1));
        Assert.True(orderPool.IsInUse(slot2));
    }

    [Fact]
    public void Rent_SlotsAcrossWordBoundary_MarkCorrectBits()
    {
        var capacity = 65;
        var orderPool = new OrderPool(capacity);
        for (int i = 0; i < capacity; i++)
        {
            var order = new RestingOrder(Guid.NewGuid(), Guid.NewGuid(), 100, 10, OrderSide.Buy, 0, TimeInForce.Gtc);
            orderPool.Rent(order);
        }

        var slotToReturn = 63;
        orderPool.Return(ref slotToReturn);

        Assert.False(orderPool.IsInUse(63));
        Assert.True(orderPool.IsInUse(62));
        Assert.True(orderPool.IsInUse(64));

        var newOrder = new RestingOrder(Guid.NewGuid(), Guid.NewGuid(), 200, 20, OrderSide.Sell, 0, TimeInForce.Gtc);
        var reusedSlot = orderPool.Rent(newOrder);

        Assert.Equal(63, reusedSlot);
        Assert.True(orderPool.IsInUse(63));
    }
}
