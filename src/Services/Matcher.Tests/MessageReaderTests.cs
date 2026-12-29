using System.Runtime.InteropServices;
using Matcher.Protocols;
using Xunit;

namespace Matcher.Tests;

public class MessageReaderTests
{
    [Fact]
    public void TryRead_ThreeMessages_ReturnsThemInOrder()
    {
        byte[] frame =
        [
            .. Build(MessageType.Commands, 4, 1, 2, 3, 4),
            .. Build(MessageType.TakeSnapshot, 0),
            .. Build(MessageType.CloseInstrument, 2, 9, 8)
        ];
        var reader = new MessageReader(frame);

        AssertNext(ref reader, MessageType.Commands, 1, 2, 3, 4);
        AssertNext(ref reader, MessageType.TakeSnapshot);
        AssertNext(ref reader, MessageType.CloseInstrument, 9, 8);
        AssertEnd(ref reader, corrupted: false);
    }

    [Fact]
    public void TryRead_EmptyFrame_ReturnsFalseNotCorrupted()
    {
        var reader = new MessageReader([]);

        AssertEnd(ref reader, corrupted: false);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    public void TryRead_TailShorterThanHeader_IsCorrupted(int tail)
    {
        byte[] frame = [.. Build(MessageType.Start, 1, 5), .. new byte[tail]];
        var reader = new MessageReader(frame);

        AssertNext(ref reader, MessageType.Start, 5);
        AssertEnd(ref reader, corrupted: true);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(int.MaxValue)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void TryRead_InvalidSize_IsCorrupted(int size)
    {
        var reader = new MessageReader(Build(MessageType.Start, size, 1, 2));

        AssertEnd(ref reader, corrupted: true);
    }

    private static byte[] Build(MessageType type, int size, params byte[] body)
    {
        var header = new byte[8];
        MemoryMarshal.Write(header, new MessageHeader(type, size));
        return [.. header, .. body];
    }

    private static void AssertNext(ref MessageReader reader, MessageType type, params byte[] body)
    {
        Assert.True(reader.TryRead(out var message, out _));
        Assert.False(reader.IsCorrupted);
        Assert.Equal(type, message.Header.Type);
        Assert.Equal(body, message.Body.ToArray());
    }

    private static void AssertEnd(ref MessageReader reader, bool corrupted)
    {
        for (var i = 0; i < 2; i++)
        {
            Assert.False(reader.TryRead(out _, out _));
            Assert.Equal(corrupted, reader.IsCorrupted);
        }
    }
}
