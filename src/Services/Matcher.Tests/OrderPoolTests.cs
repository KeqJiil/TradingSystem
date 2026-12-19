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

    [Fact]
    public void ReadFrom_AfterReturns_KeepsOrdersAndSlotOrder()
    {
        var orderPool = CreateFullPool();
        foreach (var slot in new[] { 3, 69, 64 })
        {
            var slotToReturn = slot;
            orderPool.Return(ref slotToReturn);
        }
        var snapshot = Snapshot(orderPool);

        var restored = new OrderPool(SnapshotCapacity);
        var res = restored.ReadFrom(snapshot, out var read);

        Assert.Equal(Errors.None, res);
        Assert.Equal(snapshot.Length, read);
        Assert.Equal(snapshot, Snapshot(restored));
        for (var slot = 0; slot < SnapshotCapacity; slot++)
        {
            Assert.Equal(orderPool.IsInUse(slot), restored.IsInUse(slot));
            Assert.Equal(orderPool.Get(slot), restored.Get(slot));
        }

        var order = CreateOrder();
        Assert.Equal([64, 69, 3, -1],
            [restored.Rent(order), restored.Rent(order), restored.Rent(order), restored.Rent(order)]);
    }

    [Fact]
    public void ReadFrom_PartlyFilledPool_RentsNextNewSlot()
    {
        var orderPool = new OrderPool(SnapshotCapacity);
        orderPool.Rent(CreateOrder());
        var slotToReturn = orderPool.Rent(CreateOrder());
        orderPool.Return(ref slotToReturn);

        var restored = new OrderPool(SnapshotCapacity);
        restored.ReadFrom(Snapshot(orderPool), out _);

        Assert.Equal(2, restored.Rent(CreateOrder()));
    }

    [Theory]
    [InlineData(SnapshotCapacity - 1)]
    [InlineData(SnapshotCapacity + 1)]
    public void ReadFrom_DifferentCapacity_ReturnsError(int capacity)
    {
        var snapshot = Snapshot(new OrderPool(SnapshotCapacity));

        var res = new OrderPool(capacity).ReadFrom(snapshot, out _);

        Assert.Equal(Errors.InvalidOperation, res);
    }

    [Fact]
    public void ReadFrom_Truncated_ReturnsError()
    {
        var orderPool = CreateFullPool();
        var slotToReturn = 5;
        orderPool.Return(ref slotToReturn);
        var snapshot = Snapshot(orderPool);

        for (var length = 0; length < snapshot.Length; length++)
        {
            var res = new OrderPool(SnapshotCapacity).ReadFrom(snapshot.AsSpan(0, length), out _);

            Assert.Equal(Errors.InvalidOperation, res);
        }
    }

    private const int SnapshotCapacity = 70;

    private static OrderPool CreateFullPool()
    {
        var orderPool = new OrderPool(SnapshotCapacity);
        for (var i = 0; i < SnapshotCapacity; i++)
            orderPool.Rent(CreateOrder());
        return orderPool;
    }

    private static RestingOrder CreateOrder() =>
        new(Guid.NewGuid(), Guid.NewGuid(), 100, 10, OrderSide.Buy, 0, TimeInForce.Gtc);

    private static byte[] Snapshot(OrderPool orderPool)
    {
        var buffer = new byte[orderPool.SnapshotSize];
        var written = orderPool.WriteTo(buffer);
        return buffer[..written];
    }
}
