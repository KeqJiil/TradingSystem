using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Matcher.Protocols;
using Xunit;

namespace Matcher.Tests;

public class FrameWriterTests
{
    private const int ReadyMessageSize = 12;

    [Fact]
    public void Flush_SeveralMessages_AreReadBackInOrder()
    {
        var stream = new MemoryStream();
        var writer = new FrameWriter(stream, 100);
        var ready = new ReadyMessage(1000);
        var error = new ErrorMessage(ErrorCode.InvalidSnapshot);
        var start = new StartMessage(1, 2, 3, 4);

        writer.Write(MessageType.Ready, ready);
        writer.Write(MessageType.Error, error);
        writer.Flush();
        writer.Write(MessageType.Start, start);
        writer.Flush();

        stream.Position = 0;
        var frames = new FrameReader(stream, 100);

        Assert.True(frames.TryRead(out var body));
        var messages = new MessageReader(body);
        AssertNext(ref messages, MessageType.Ready, ready);
        AssertNext(ref messages, MessageType.Error, error);
        AssertEnd(ref messages);

        Assert.True(frames.TryRead(out body));
        messages = new MessageReader(body);
        AssertNext(ref messages, MessageType.Start, start);
        AssertEnd(ref messages);

        Assert.False(frames.TryRead(out _));
        Assert.False(frames.IsCorrupted);
    }

    [Fact]
    public void Write_BeforeFlush_SendsNothing()
    {
        var stream = new MemoryStream();
        var writer = new FrameWriter(stream, 100);

        writer.Write(MessageType.Ready, new ReadyMessage(1));

        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public void Flush_NothingWritten_SendsNothing()
    {
        var stream = new MemoryStream();

        new FrameWriter(stream, 100).Flush();

        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public void Write_NoSpaceLeft_SendsWrittenMessagesAndStartsNextFrame()
    {
        var stream = new MemoryStream();
        var writer = new FrameWriter(stream, ReadyMessageSize * 2 - 1);

        writer.Write(MessageType.Ready, new ReadyMessage(1));
        writer.Write(MessageType.Ready, new ReadyMessage(2));
        writer.Flush();

        stream.Position = 0;
        var frames = new FrameReader(stream, 100);
        for (var i = 1; i <= 2; i++)
        {
            Assert.True(frames.TryRead(out var body));
            var messages = new MessageReader(body);
            AssertNext(ref messages, MessageType.Ready, new ReadyMessage(i));
            AssertEnd(ref messages);
        }

        Assert.False(frames.TryRead(out _));
    }

    [Fact]
    public void Write_ExactlyMaxLength_StaysInOneFrame()
    {
        var stream = new MemoryStream();
        var writer = new FrameWriter(stream, ReadyMessageSize * 2);

        writer.Write(MessageType.Ready, new ReadyMessage(1));
        writer.Write(MessageType.Ready, new ReadyMessage(2));

        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public void WriteAndRead_AfterWarmup_DoesNotAllocate()
    {
        var stream = new MemoryStream(new byte[1000]);
        var writer = new FrameWriter(stream, 100);
        var frames = new FrameReader(stream, 100);
        RoundTrip(stream, writer, frames, 1000);

        var before = GC.GetAllocatedBytesForCurrentThread();
        RoundTrip(stream, writer, frames, 1000);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    private static void RoundTrip(MemoryStream stream, FrameWriter writer, FrameReader frames, int count)
    {
        for (var i = 0; i < count; i++)
        {
            stream.Position = 0;
            writer.Write(MessageType.Ready, new ReadyMessage(i));
            writer.Flush();

            stream.Position = 0;
            frames.TryRead(out var body);
            var messages = new MessageReader(body);
            messages.TryRead(out _, out _);
        }
    }

    private static void AssertNext<T>(ref MessageReader reader, MessageType type, T expected) where T : unmanaged
    {
        Assert.True(reader.TryRead(out var message, out _));
        Assert.Equal(type, message.Header.Type);
        Assert.Equal(Unsafe.SizeOf<T>(), message.Body.Length);
        Assert.Equal(expected, MemoryMarshal.Read<T>(message.Body));
    }

    private static void AssertEnd(ref MessageReader reader)
    {
        Assert.False(reader.TryRead(out _, out _));
        Assert.False(reader.IsCorrupted);
    }
}
