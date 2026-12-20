namespace Matcher.Protocols;

public readonly ref struct Message(MessageHeader header, ReadOnlySpan<byte> body)
{
    public MessageHeader Header { get; } = header;
    public ReadOnlySpan<byte> Body { get; } = body;
}