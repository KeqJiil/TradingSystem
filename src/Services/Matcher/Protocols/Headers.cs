namespace Matcher.Protocols;

public readonly record struct FrameHeader(int Length);
public readonly record struct MessageHeader(MessageType Type, int Size);