using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Matcher.Core;
using Matcher.Core.Commands;
using Matcher.Core.Enums;
using Matcher.Core.Events;
using Matcher.Protocols;
using Xunit;

namespace Matcher.Tests;

public class MatcherLoopTests
{
    internal const int MaxLength = 100_000;
    internal static readonly StartMessage ValidStart = new(1, 100, 100, 2);

    [Fact]
    public void Run_NothingSent_ReturnsZeroWithoutReplies()
    {
        var (exitCode, replies) = Run();

        Assert.Equal(0, exitCode);
        Assert.Empty(replies);
    }

    [Fact]
    public void Run_Start_RepliesReady()
    {
        var (exitCode, replies) = Run(Frame(Message(MessageType.Start, ValidStart)));

        Assert.Equal(0, exitCode);
        var reply = Assert.Single(Assert.Single(replies));
        Assert.Equal(MessageType.Ready, reply.Type);
        Assert.Equal(new ReadyMessage(1000), MemoryMarshal.Read<ReadyMessage>(reply.Body));
    }

    [Fact]
    public void Run_CommandsInSeveralFrames_RepliesWithEngineEventsPerFrame()
    {
        IncomingEvent[] first = [Order(OrderSide.Buy), Order(OrderSide.Sell), Order(OrderSide.Buy)];
        IncomingEvent[] second = [Order(OrderSide.Sell)];

        var (exitCode, replies) = Run(
            Frame(Message(MessageType.Start, ValidStart)),
            Frame(Message(MessageType.Commands, first)),
            Frame(Message(MessageType.Commands, second)));

        var engine = new MatchingEngine(100, 100, 2);
        Assert.Equal(0, exitCode);
        Assert.Equal(3, replies.Count);
        Assert.Equal(Process(engine, first), Events(replies[1]));
        Assert.Equal(Process(engine, second), Events(replies[2]));
    }

    [Fact]
    public void Run_StartWithSmallSizes_CreatesEngineWithThem()
    {
        IncomingEvent[] commands = [Order(OrderSide.Buy), Order(OrderSide.Buy), Order(OrderSide.Buy, stockIndex: 1)];

        var (_, replies) = Run(
            Frame(Message(MessageType.Start, new StartMessage(1, 1, 10, 1))),
            Frame(Message(MessageType.Commands, commands)));

        Assert.Equal(Process(new MatchingEngine(1, 10, 1), commands), Events(replies[1]));
    }

    [Fact]
    public void Run_CommandsBeforeStart_FailsWithEngineIsNotCreated()
    {
        AssertFails(ErrorCode.EngineIsNotCreated, Frame(Message(MessageType.Commands, Order(OrderSide.Buy))));
    }

    [Fact]
    public void Run_SecondStart_FailsWithUnexpectedMessage()
    {
        var start = Frame(Message(MessageType.Start, ValidStart));

        AssertFails(ErrorCode.UnexpectedMessage, start, start);
    }

    [Fact]
    public void Run_WrongVersion_FailsWithVersionMismatch()
    {
        AssertFails(ErrorCode.VersionMismatch, Frame(Message(MessageType.Start, ValidStart with { Version = 2 })));
    }

    [Fact]
    public void Run_UnknownType_FailsWithUnknownMessageType()
    {
        AssertFails(ErrorCode.UnknownMessageType, Frame(Message((MessageType)55, 1)));
    }

    [Fact]
    public void Run_StartBodyOfWrongSize_FailsWithInvalidLength()
    {
        AssertFails(ErrorCode.InvalidLength, Frame(Message(MessageType.Start, 1, 2)));
    }

    [Fact]
    public void Run_CommandsBodyOfWrongSize_FailsWithInvalidLength()
    {
        AssertFails(ErrorCode.InvalidLength,
            Frame(Message(MessageType.Start, ValidStart)),
            Frame(Message(MessageType.Commands, 1, 2, 3)));
    }

    [Fact]
    public void Run_MessageCutInsideFrame_FailsWithInvalidLength()
    {
        AssertFails(ErrorCode.InvalidLength, Frame(Message(MessageType.Start, ValidStart)[..^1]));
    }

    [Fact]
    public void Run_StreamEndsInsideFrame_FailsWithInvalidLength()
    {
        AssertFails(ErrorCode.InvalidLength, Frame(Message(MessageType.Start, ValidStart))[..^1]);
    }

    [Fact]
    public void Run_FailureInsideFrame_IgnoresFollowingFrames()
    {
        var (exitCode, replies) = Run(
            Frame(Message((MessageType)55, 1)),
            Frame(Message(MessageType.Start, ValidStart)));

        Assert.Equal(1, exitCode);
        Assert.Single(replies);
    }

    [Fact]
    public void Run_RestoreFromTakenSnapshot_ContinuesLikeOriginal()
    {
        var start = Frame(Message(MessageType.Start, ValidStart));
        var before = Frame(Message(MessageType.Commands, Order(OrderSide.Buy), Order(OrderSide.Buy)));
        var after = Frame(Message(MessageType.Commands, Order(OrderSide.Sell), Order(OrderSide.Sell)));

        var (exitCode, original) = Run(start, before, Frame(Message<byte>(MessageType.TakeSnapshot)), after);

        Assert.Equal(0, exitCode);
        Assert.Equal(4, original.Count);
        var snapshot = Assert.Single(original[2]);
        Assert.Equal(MessageType.Snapshot, snapshot.Type);

        var (_, restored) = Run(Frame(Message(MessageType.Restore, snapshot.Body)), after);

        Assert.Equal(2, restored.Count);
        Assert.Equal(MessageType.Ready, Assert.Single(restored[0]).Type);
        Assert.Contains(Events(original[3]), e => e.EventKind == EventKind.Filled);
        Assert.Equal(Events(original[3]), Events(restored[1]));
    }

    [Fact]
    public void Run_BrokenSnapshot_FailsWithInvalidSnapshot()
    {
        AssertFails(ErrorCode.InvalidSnapshot, Frame(Message<byte>(MessageType.Restore, 1, 2, 3)));
    }

    [Fact]
    public void Run_RestoreAfterStart_FailsWithUnexpectedMessage()
    {
        AssertFails(ErrorCode.UnexpectedMessage,
            Frame(Message(MessageType.Start, ValidStart)),
            Frame(Message<byte>(MessageType.Restore, 1, 2, 3)));
    }

    [Fact]
    public void Run_TakeSnapshotBeforeStart_FailsWithEngineIsNotCreated()
    {
        AssertFails(ErrorCode.EngineIsNotCreated, Frame(Message<byte>(MessageType.TakeSnapshot)));
    }

    [Fact]
    public void Run_TakeSnapshotAfterCommandsInSameFrame_FailsWithUnexpectedMessage()
    {
        AssertFails(ErrorCode.UnexpectedMessage,
            Frame(Message(MessageType.Start, ValidStart)),
            Frame([.. Message(MessageType.Commands, Order(OrderSide.Buy)), .. Message<byte>(MessageType.TakeSnapshot)]));
    }

    [Fact]
    public void Run_AddInstrument_RepliesWithPositionThatAcceptsOrders()
    {
        var (exitCode, replies) = Run(
            Frame(Message(MessageType.Start, ValidStart)),
            Frame(Message(MessageType.AddInstrument, 100)),
            Frame(Message(MessageType.Commands, Order(OrderSide.Buy, stockIndex: 2))));

        Assert.Equal(0, exitCode);
        Assert.Equal(3, replies.Count);
        var reply = Assert.Single(replies[1]);
        Assert.Equal(MessageType.InstrumentPosition, reply.Type);
        Assert.Equal(2, MemoryMarshal.Read<int>(reply.Body));
        Assert.Equal(EventKind.Accepted, Assert.Single(Events(replies[2])).EventKind);
    }

    [Fact]
    public void Run_CloseInstrumentWithoutDayOrders_RepliesInstrumentClosed()
    {
        var (exitCode, replies) = Run(
            Frame(Message(MessageType.Start, ValidStart)),
            Frame(Message(MessageType.Commands, Order(OrderSide.Buy))),
            Frame(Message(MessageType.CloseInstrument, 1u)));

        Assert.Equal(0, exitCode);
        Assert.Equal(3, replies.Count);
        var reply = Assert.Single(replies[2]);
        Assert.Equal(MessageType.InstrumentClosed, reply.Type);
        Assert.Equal(1u, MemoryMarshal.Read<uint>(reply.Body));
    }

    [Fact]
    public void Run_CloseInstrumentWithDayOrders_RepliesInstrumentClosedThenExpired()
    {
        var gtc = Order(OrderSide.Buy);
        var day = Order(OrderSide.Buy) with { TimeInForce = TimeInForce.Day };

        var (exitCode, replies) = Run(
            Frame(Message(MessageType.Start, ValidStart)),
            Frame(Message(MessageType.Commands, gtc, day)),
            Frame(Message(MessageType.CloseInstrument, 0u)));

        Assert.Equal(0, exitCode);
        Assert.Equal(3, replies.Count);
        Assert.Equal(MessageType.InstrumentClosed, replies[2][0].Type);
        Assert.Equal([MatcherEvent.Expired(day.OrderId)], Events(replies[2][1..]));
    }

    [Fact]
    public void Run_CloseUnknownInstrument_FailsWithMatcherCoreError()
    {
        AssertFails(ErrorCode.MatcherCoreError,
            Frame(Message(MessageType.Start, ValidStart)),
            Frame(Message(MessageType.CloseInstrument, 2u)));
    }

    [Fact]
    public void Run_OpenClosedInstrument_AcceptsOrdersAgain()
    {
        var (exitCode, replies) = Run(
            Frame(Message(MessageType.Start, ValidStart)),
            Frame(Message(MessageType.CloseInstrument, 0u)),
            Frame(Message(MessageType.Commands, Order(OrderSide.Buy))),
            Frame(Message(MessageType.OpenInstrument, 0u)),
            Frame(Message(MessageType.Commands, Order(OrderSide.Buy))));

        Assert.Equal(0, exitCode);
        Assert.Equal(5, replies.Count);
        Assert.NotEqual(EventKind.Accepted, Assert.Single(Events(replies[2])).EventKind);
        Assert.Equal(EventKind.Accepted, Assert.Single(Events(replies[4])).EventKind);
    }

    [Theory]
    [InlineData(0, 100, 2)]
    [InlineData(-5, 100, 2)]
    [InlineData(100, 0, 2)]
    [InlineData(100, -5, 2)]
    [InlineData(100, 100, -5)]
    public void Run_StartWithInvalidSizes_FailsWithInvalidStart(int poolCapacity, int maxLevels, int maxInstruments)
    {
        AssertFails(ErrorCode.InvalidStart,
            Frame(Message(MessageType.Start, new StartMessage(1, poolCapacity, maxLevels, maxInstruments))));
    }

    [Fact]
    public void Run_NoCommandsInMessage_RepliesOnlyEnd()
    {
        var (exitCode, replies) = Run(
            Frame(Message(MessageType.Start, ValidStart)),
            Frame(Message<byte>(MessageType.Commands)));

        Assert.Equal(0, exitCode);
        Assert.Equal(2, replies.Count);
        Assert.Empty(replies[1]);
    }

    [Fact]
    public void Run_TooManyCommands_FailsWithInvalidLength()
    {
        var commands = Enumerable.Range(0, 1001).Select(_ => Order(OrderSide.Buy)).ToArray();

        AssertFails(ErrorCode.InvalidLength,
            Frame(Message(MessageType.Start, ValidStart)),
            Frame(Message(MessageType.Commands, commands)));
    }

    [Theory]
    [InlineData(64)]
    [InlineData(128)]
    [InlineData(150)]
    public void Run_ReplyLargerThanWriterBuffer_IsSentInSeveralFrames(int writerMaxLength)
    {
        IncomingEvent[] commands = [Order(OrderSide.Buy), Order(OrderSide.Buy), Order(OrderSide.Sell)];
        var input = new MemoryStream([
            .. Frame(Message(MessageType.Start, ValidStart)),
            .. Frame(Message(MessageType.Commands, commands)),
            .. Frame(Message((MessageType)55, 1))
        ]);
        var output = new MemoryStream();

        Assert.Equal(1, new MatcherLoop(input, output, MaxLength, writerMaxLength).Run());

        output.Position = 0;
        var reader = new FrameReader(output, writerMaxLength);
        Assert.Equal(MessageType.Ready, Assert.Single(ReadReply(reader)!).Type);
        Assert.Equal(Process(new MatchingEngine(100, 100, 2), commands), Events(ReadReply(reader)!));
        Assert.Equal(MessageType.Error, Assert.Single(ReadReply(reader)!).Type);
    }

    [Fact]
    public void Run_OpenInstrument_RepliesWithItsPosition()
    {
        var (exitCode, replies) = Run(
            Frame(Message(MessageType.Start, ValidStart)),
            Frame(Message(MessageType.OpenInstrument, 1u)));

        Assert.Equal(0, exitCode);
        var reply = Assert.Single(replies[1]);
        Assert.Equal(MessageType.InstrumentPosition, reply.Type);
        Assert.Equal(1u, MemoryMarshal.Read<uint>(reply.Body));
    }

    [Fact]
    public void Run_OpenUnknownInstrument_FailsWithInvalidPosition()
    {
        AssertFails(ErrorCode.InvalidPosition,
            Frame(Message(MessageType.Start, ValidStart)),
            Frame(Message(MessageType.OpenInstrument, 2u)));
    }

    [Fact]
    public async Task Run_OverSocket_RepliesToEachFrameBeforeNextIsSent()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var gateway = new TcpClient();
        await gateway.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
        using var matcher = await listener.AcceptTcpClientAsync();
        var matcherStream = matcher.GetStream();
        var gatewayStream = gateway.GetStream();
        gatewayStream.ReadTimeout = 5000;

        var loop = Task.Run(() => new MatcherLoop(matcherStream, matcherStream, MaxLength, MaxLength).Run());
        var reader = new FrameReader(gatewayStream, MaxLength);

        gatewayStream.Write(Frame(Message(MessageType.Start, ValidStart)));
        Assert.Equal(MessageType.Ready, Assert.Single(ReadReply(reader)!).Type);

        gatewayStream.Write(Frame(Message(MessageType.Commands, Order(OrderSide.Buy), Order(OrderSide.Sell))));
        Assert.Equal(3, Events(ReadReply(reader)!).Length);

        gateway.Client.Shutdown(SocketShutdown.Send);
        Assert.Equal(0, await loop.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    private static void AssertFails(ErrorCode expected, params byte[][] frames)
    {
        var (exitCode, replies) = Run(frames);

        Assert.Equal(1, exitCode);
        var (type, body) = replies[^1][^1];
        Assert.Equal(MessageType.Error, type);
        Assert.Equal(expected, MemoryMarshal.Read<ErrorMessage>(body).Code);
    }

    private static (int ExitCode, List<List<(MessageType Type, byte[] Body)>> Replies) Run(params byte[][] frames)
    {
        var output = new MemoryStream();
        var exitCode = new MatcherLoop(new MemoryStream(frames.SelectMany(f => f).ToArray()), output, MaxLength,
            MaxLength).Run();

        output.Position = 0;
        var reader = new FrameReader(output, MaxLength);
        var replies = new List<List<(MessageType, byte[])>>();
        while (ReadReply(reader) is { } reply) replies.Add(reply);

        Assert.False(reader.IsCorrupted);
        return (exitCode, replies);
    }

    internal static List<(MessageType Type, byte[] Body)>? ReadReply(FrameReader reader)
    {
        if (!reader.TryRead(out var body)) return null;

        var reply = new List<(MessageType Type, byte[] Body)>();
        while (true)
        {
            var messages = new MessageReader(body);
            while (messages.TryRead(out var message, out _)) reply.Add((message.Header.Type, message.Body.ToArray()));
            Assert.False(messages.IsCorrupted);

            if (reply[^1].Type == MessageType.Error) return reply;
            if (reply[^1].Type == MessageType.End) break;
            Assert.True(reader.TryRead(out body), "Reply has neither End nor Error");
        }

        var end = MemoryMarshal.Read<EndMessage>(reply[^1].Body);
        reply.RemoveAt(reply.Count - 1);
        Assert.Equal(reply.Count(message => message.Type == MessageType.Events), end.EventsCount);
        return reply;
    }

    internal static MatcherEvent[] Events(List<(MessageType Type, byte[] Body)> reply)
    {
        Assert.All(reply, message => Assert.Equal(MessageType.Events, message.Type));
        return reply.SelectMany(message => MemoryMarshal.Cast<byte, MatcherEvent>(message.Body).ToArray()).ToArray();
    }

    private static MatcherEvent[] Process(MatchingEngine engine, IncomingEvent[] commands) =>
        commands.SelectMany(command => engine.Process(command).ToArray()).ToArray();

    internal static byte[] Message<T>(MessageType type, params T[] items) where T : unmanaged
    {
        var body = MemoryMarshal.AsBytes(items.AsSpan());
        var header = new byte[8];
        MemoryMarshal.Write(header, new MessageHeader(type, body.Length));
        return [.. header, .. body];
    }

    internal static byte[] Frame(byte[] body)
    {
        var header = new byte[4];
        MemoryMarshal.Write(header, new FrameHeader(body.Length));
        return [.. header, .. body];
    }

    internal static IncomingEvent Order(OrderSide side, int stockIndex = 0) =>
        new(Guid.NewGuid(), Guid.NewGuid(), 0, 100, stockIndex, 5, OrderType.Limit, side, TimeInForce.Gtc,
            IncomingEventKind.PlaceOrderRequest);
}
