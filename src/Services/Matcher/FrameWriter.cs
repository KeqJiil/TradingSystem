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

    public void Flush()
    {
        MemoryMarshal.Write(_buffer, new FrameHeader(_position - 4));
        stream.Write(_buffer.AsSpan(0, _position));
        _position = 4;
    }
}