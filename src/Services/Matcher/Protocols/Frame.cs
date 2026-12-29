namespace Matcher.Protocols;

public readonly ref struct Frame(FrameHeader header, ReadOnlySpan<byte> body)
{
    public FrameHeader FrameHeader { get; } = header;
    public ReadOnlySpan<byte> Body { get; } = body;
};