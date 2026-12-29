using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Matcher.Protocols;

namespace Matcher;

internal ref struct MessageReader(ReadOnlySpan<byte> body)
{
    public bool IsCorrupted { get; private set; }
    private ReadOnlySpan<byte> _rest = body;

    public bool TryRead(out Message message, out int read)
    {
        IsCorrupted = true;
        read = 0;
        message = new Message();

        if (_rest.IsEmpty)
        {
            IsCorrupted = false;
            return false;
        }
        
        if (_rest.Length < Unsafe.SizeOf<MessageHeader>()) return false;
        read += Unsafe.SizeOf<MessageHeader>();
        
        var headers = MemoryMarshal.Read<MessageHeader>(_rest);

        if (headers.Size < 0 || headers.Size > _rest.Length - Unsafe.SizeOf<MessageHeader>()) return false;
        
        message = new Message(headers, _rest.Slice(read, headers.Size));
        read += headers.Size;
        IsCorrupted = false;

        _rest = _rest[read..];
        
        return true;
    }
};