using System.Runtime.InteropServices;
using Matcher.Core;
using Matcher.Core.Commands;
using Matcher.Core.Enums;
using Matcher.Core.Events;
using Xunit;

namespace Matcher.Tests;

public class MatchingEngineSnapshotTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(10_000)]
    public void Restore_RandomStream_ProducesSameEvents(int commandsBeforeSnapshot)
    {
        var commands = MatchingEngineDeterminismTests.Generate(20_000);
        var original = CreateEngine();
        foreach (var cmd in commands[..commandsBeforeSnapshot])
            original.Process(cmd);
        var snapshot = Snapshot(original);

        var restored = Restore(snapshot);

        Assert.Equal(snapshot, Snapshot(restored));
        for (var i = commandsBeforeSnapshot; i < commands.Length; i++)
            Assert.True(original.Process(commands[i]).SequenceEqual(restored.Process(commands[i])), $"command {i}");
        Assert.Equal(Snapshot(original), Snapshot(restored));
    }

    [Fact]
    public void Restore_AddedAndClosedInstruments_KeepsState()
    {
        var original = CreateEngine();
        var added = original.AddInstrument(50);
        original.CloseInstrument(1, out _);
        var maker = Limit(OrderSide.Sell, added, TimeInForce.Gtc);
        var dayOrder = Limit(OrderSide.Buy, 0, TimeInForce.Day);
        original.Process(maker);
        original.Process(dayOrder);

        var restored = Restore(Snapshot(original));

        var closed = restored.Process(Limit(OrderSide.Buy, 1, TimeInForce.Gtc)).ToArray();
        Assert.Equal(EventKind.Rejected, Assert.Single(closed).EventKind);

        var traded = restored.Process(Limit(OrderSide.Buy, added, TimeInForce.Gtc)).ToArray();
        Assert.Contains(traded, e => e.EventKind == EventKind.Filled);

        restored.CloseInstrument(0, out var events);
        var expired = Assert.Single(events.ToArray());
        Assert.Equal(EventKind.Expired, expired.EventKind);
        Assert.Equal(dayOrder.OrderId, expired.OrderId);

        Assert.Equal(added + 1, restored.AddInstrument(50));
    }

    [Fact]
    public void Restore_WrongLength_ReturnsError()
    {
        var original = new MatchingEngine(poolCapacity: 4, maxLevels: 5, maxInstruments: 2);
        original.Process(Limit(OrderSide.Buy, 0, TimeInForce.Gtc));
        original.Process(Limit(OrderSide.Sell, 1, TimeInForce.Gtc));
        var snapshot = Snapshot(original);

        for (var length = 0; length < snapshot.Length; length++)
            AssertRejected(snapshot[..length]);

        AssertRejected([.. snapshot, 0]);
    }

    [Theory]
    [InlineData(PoolCapacityOffset, 0)]
    [InlineData(PoolCapacityOffset, -1)]
    [InlineData(PoolCapacityOffset, 199)]
    [InlineData(BookSlotsOffset, -1)]
    [InlineData(BookSlotsOffset, 1)]
    [InlineData(BookSlotsOffset, int.MaxValue)]
    [InlineData(AvailableBooksOffset, -1)]
    [InlineData(AvailableBooksOffset, 1)]
    [InlineData(AvailableBooksOffset, 13)]
    public void Restore_InvalidHeader_ReturnsError(int offset, int value)
    {
        var snapshot = Snapshot(CreateEngine());
        MemoryMarshal.Write(snapshot.AsSpan(offset), value);

        AssertRejected(snapshot);
    }

    private const int PoolCapacityOffset = 0;
    private const int BookSlotsOffset = 4;
    private const int AvailableBooksOffset = 8;

    private static MatchingEngine CreateEngine() =>
        new(poolCapacity: 200, maxLevels: 100, maxInstruments: 2, maxLevelsByStock: [100, 3]);

    private static byte[] Snapshot(MatchingEngine engine)
    {
        var buffer = new byte[engine.SnapshotSize];
        var written = engine.GetSnapshot(buffer);
        return buffer[..written];
    }

    private static MatchingEngine Restore(byte[] snapshot)
    {
        Assert.Equal(Errors.None, MatchingEngine.Restore(snapshot, out var engine));
        Assert.NotNull(engine);
        return engine;
    }

    private static void AssertRejected(byte[] snapshot)
    {
        Assert.Equal(Errors.InvalidOperation, MatchingEngine.Restore(snapshot, out var engine));
        Assert.Null(engine);
    }

    private static IncomingEvent Limit(OrderSide side, int stock, TimeInForce tif) =>
        new(Guid.NewGuid(), Guid.NewGuid(), 0, 100, stock, 10, OrderType.Limit, side, tif,
            IncomingEventKind.PlaceOrderRequest);
}
