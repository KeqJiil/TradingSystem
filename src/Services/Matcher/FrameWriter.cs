using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Matcher.Protocols;

namespace Matcher;

internal sealed class FrameWriter(Stream stream, int maxLength)
{
    private readonly byte[] _buffer = new byte[maxLength + 4];
    private int _position = 4;
    
    public bool TryWrite<T>(MessageType type, in T message) where T : unmanaged
    {
        if (_buffer.Length - _position < Unsafe.SizeOf<MessageHeader>() + Unsafe.SizeOf<T>()) return false;
        
        var header = new MessageHeader {Type = type, Size = Unsafe.SizeOf<T>()};
        
        MemoryMarshal.Write(_buffer.AsSpan(_position), header);
        _position += Unsafe.SizeOf<MessageHeader>();

        MemoryMarshal.Write(_buffer.AsSpan(_position), message);
        _position += Unsafe.SizeOf<T>();

        return true;
    }

    public bool TryWriteFrame(MessageType type, ReadOnlySpan<byte> body)
    {
        if (_position != 4) return false;

        Span<byte> headers = stackalloc byte[12];
        MemoryMarshal.Write(headers, new FrameHeader(8 + body.Length));
        MemoryMarshal.Write(headers[4..], new MessageHeader(type, body.Length));

        stream.Write(headers);
        stream.Write(body);
        return true;
    }
    
    public void Flush()
    {
        if (_position == 4) return;
        
        MemoryMarshal.Write(_buffer, new FrameHeader(_position - 4));
        stream.Write(_buffer.AsSpan(0, _position));
        _position = 4;
    }
}