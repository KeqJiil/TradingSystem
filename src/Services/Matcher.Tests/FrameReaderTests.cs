using System.IO.Pipes;
using System.Runtime.InteropServices;
using Matcher.Protocols;
using Xunit;

namespace Matcher.Tests;

public class FrameReaderTests
{
    private const int MaxLength = 10;

    [Fact]
    public void TryRead_TwoFrames_ReturnsThemInOrder()
    {
        var reader = CreateReader([.. Build(3, 1, 2, 3), .. Build(2, 4, 5)]);

        AssertNext(reader, 1, 2, 3);
        AssertNext(reader, 4, 5);
        AssertEnd(reader, corrupted: false);
    }

    [Fact]
    public void TryRead_EmptyStream_ReturnsFalseNotCorrupted()
    {
        AssertEnd(CreateReader([]), corrupted: false);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(MaxLength)]
    public void TryRead_BoundaryLength_ReturnsWholeBody(int length)
    {
        var body = Enumerable.Range(1, length).Select(i => (byte)i).ToArray();
        var reader = CreateReader([.. Build(length, body), .. Build(1, 7)]);

        AssertNext(reader, body);
        AssertNext(reader, 7);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(MaxLength + 1)]
    [InlineData(int.MaxValue)]
    public void TryRead_InvalidLength_StaysCorrupted(int length)
    {
        AssertEnd(CreateReader([.. Build(length), .. Build(1, 7)]), corrupted: true);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(6)]
    public void TryRead_StreamEndsInsideFrame_IsCorrupted(int bytesArrived)
    {
        var frame = Build(3, 1, 2, 3);

        AssertEnd(CreateReader(frame[..bytesArrived]), corrupted: true);
    }

    [Fact]
    public async Task TryRead_BytesArriveOneByOne_ReturnsWholeFrames()
    {
        await using var output = new AnonymousPipeServerStream(PipeDirection.Out);
        await using var input = new AnonymousPipeClientStream(PipeDirection.In, output.ClientSafePipeHandle);
        var writing = Task.Run(() =>
        {
            foreach (var b in (byte[])[.. Build(3, 1, 2, 3), .. Build(2, 4, 5)])
            {
                output.WriteByte(b);
                Thread.Sleep(1);
            }

            output.Dispose();
        });

        var reader = new FrameReader(input, MaxLength);

        AssertNext(reader, 1, 2, 3);
        AssertNext(reader, 4, 5);
        AssertEnd(reader, corrupted: false);
        await writing;
    }

    private static FrameReader CreateReader(byte[] bytes) => new(new MemoryStream(bytes), MaxLength);

    private static byte[] Build(int length, params byte[] body)
    {
        var header = new byte[4];
        MemoryMarshal.Write(header, new FrameHeader(length));
        return [.. header, .. body];
    }

    private static void AssertNext(FrameReader reader, params byte[] expected)
    {
        Assert.True(reader.TryRead(out var body));
        Assert.False(reader.IsCorrupted);
        Assert.Equal(expected, body.ToArray());
    }

    private static void AssertEnd(FrameReader reader, bool corrupted)
    {
        for (var i = 0; i < 2; i++)
        {
            Assert.False(reader.TryRead(out _));
            Assert.Equal(corrupted, reader.IsCorrupted);
        }
    }
}
