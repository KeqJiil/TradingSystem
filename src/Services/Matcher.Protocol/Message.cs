using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Matcher.Protocols;

public readonly ref struct Message(MessageHeader header, ReadOnlySpan<byte> body)
{
    public MessageHeader Header { get; } = header;
    public ReadOnlySpan<byte> Body { get; } = body;
    
    public bool TryReadMany<T>(out ReadOnlySpan<T> values) where T : unmanaged
    {
        values = default;
        if (Body.Length % Unsafe.SizeOf<T>() != 0) return false;
        values = MemoryMarshal.Cast<byte, T>(Body);
        return true;
    }
    
    public bool TryRead<T>(out T value) where T : unmanaged
    {
        value = default;
        if (Body.Length != Unsafe.SizeOf<T>()) return false;
        value = MemoryMarshal.Read<T>(Body);
        return true;
    }
}