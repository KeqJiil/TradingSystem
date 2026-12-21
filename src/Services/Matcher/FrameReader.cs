using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Matcher.Protocols;

namespace Matcher;

internal sealed class FrameReader(Stream stream, int maxLength)
{
    private readonly Stream _readStream = stream;
    private readonly int _maxLength = maxLength;
    private readonly byte[] _buffer = new byte[maxLength];
    
    public bool IsCorrupted { get; private set; }

    public bool TryRead(out ReadOnlySpan<byte> body)
    {
        body = new ReadOnlySpan<byte>();
        
        if (IsCorrupted) return false;

        IsCorrupted = true;
        
        Span<byte> headerBuffer = stackalloc byte[Unsafe.SizeOf<FrameHeader>()];
        var headerRead = _readStream.ReadAtLeast(headerBuffer, headerBuffer.Length, throwOnEndOfStream: false);

        if (headerRead == 0)
        {
            IsCorrupted = false;
            return false;
        }
        
        if (headerRead < Unsafe.SizeOf<FrameHeader>()) return false;

        var header = MemoryMarshal.Read<FrameHeader>(headerBuffer);
        if (header.Length < 0 || header.Length > _maxLength) return false;

        var frameSizeSpan = _buffer.AsSpan(0, header.Length);
        var bodyRead = _readStream.ReadAtLeast(frameSizeSpan, header.Length, throwOnEndOfStream: false);
        if (bodyRead < header.Length) return false;

        body = frameSizeSpan;
        IsCorrupted = false;
        
        return true;
    }
}