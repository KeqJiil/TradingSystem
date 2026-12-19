using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Matcher.Core.Enums;
using Matcher.Core.Books;

namespace Matcher.Core;

internal sealed class OrderPool(int poolCapacity = 1000)
{
    private readonly int _capacity = poolCapacity;
    private readonly RestingOrder[] _orders = new RestingOrder[poolCapacity];
    private int _count;
    private FreeList _freeList = new(poolCapacity);
    private readonly ulong[] _bitmask = new ulong[(poolCapacity + 63) / 64];

    public ref RestingOrder Get(int slot)
    {
        return ref _orders[slot];
    }

    public int Rent(in RestingOrder order)
    {
        if (_count == _capacity && _freeList.Offset == 0) return -1;

        if (_count != _capacity)
        {
            _orders[_count] = order;

            var shift = _count / 64;
            var bit = _count % 64;
            _bitmask[shift] |= 1UL << bit;

            return _count++;
        }

        var index = _freeList.Remove();
        if (index != -1)
        {
            var shift = index / 64;
            var bit = index % 64;
            _bitmask[shift] |= 1UL << bit;

            _orders[index] = order;
            return index;
        }

        return -1;
    }

    public int Return(ref int index)
    {
        if (index < 0 || index >= _count) return -1;

        var shift = index / 64;
        var bit = index % 64;
        var bytes = _bitmask[shift];
        var exists = 0 == (bytes ^ (bytes | (1UL << bit)));

        if (!exists) FailFast.Fatal("Double Free detected in OrderPool");

        _freeList.Add(index);
        index = -1;

        _bitmask[shift] &= ~(1UL << bit);

        return 0;
    }

    public bool IsInUse(int slot)
    {
        var shift = slot / 64;
        var bit = slot % 64;
        return slot >= 0 && slot < _count && (_bitmask[shift] ^ (_bitmask[shift] | (1UL << bit))) == 0;
    }

    public int SnapshotSize => 8 + Unsafe.SizeOf<RestingOrder>() * _capacity +
                               Unsafe.SizeOf<ulong>() * (poolCapacity + 63) / 64 + _freeList.SizeOf;

    public int WriteTo(Span<byte> destination)
    {
        var written = 0;
        
        MemoryMarshal.Write(destination, _count);
        written += 4;
        
        MemoryMarshal.Write(destination[written..], _capacity);
        written += 4;

        var bytes = MemoryMarshal.AsBytes(_orders.AsSpan(0, _count));
        bytes.CopyTo(destination[written..]);
        written += Unsafe.SizeOf<RestingOrder>() * _count;

        var bytesBitmask = MemoryMarshal.AsBytes(_bitmask);
        bytesBitmask.CopyTo(destination[written..]);
        written += bytesBitmask.Length;

        written += _freeList.WriteTo(destination[written..]);
        
        return written;
    }

    public Errors ReadFrom(ReadOnlySpan<byte> source, out int read)
    {
        read = 0;
        if (source.Length < 8) return Errors.InvalidOperation;


        var count = MemoryMarshal.Read<int>(source);
        var capacity = MemoryMarshal.Read<int>(source[4..]);
        if (capacity != _capacity || count < 0 || count > _capacity) return Errors.InvalidOperation;
        
        var red = 8;
        var orders = MemoryMarshal.AsBytes(_orders.AsSpan(0, count));
        var bitmask = MemoryMarshal.AsBytes(_bitmask.AsSpan());
        if (source.Length < red + orders.Length + bitmask.Length) return Errors.InvalidOperation;

        source.Slice(red, orders.Length).CopyTo(orders);
        red += orders.Length;

        source.Slice(red, bitmask.Length).CopyTo(bitmask);
        red += bitmask.Length;

        var result = _freeList.ReadFrom(source[red..], out var freeRead);
        if (result != Errors.None || _freeList.Offset > count) return Errors.InvalidOperation;
        red += freeRead;

        _count = count;
        read = red;
        return Errors.None;
    }

    private struct FreeList(int capacity)
    {
        public int Offset = 0;
        private readonly int[] _freeList = new int[capacity];

        public int SizeOf => 4 + sizeof(int) * _freeList.Length;

        public int WriteTo(Span<byte> destination)
        {
            MemoryMarshal.Write(destination, in Offset);
            var bytes = MemoryMarshal.AsBytes(_freeList.AsSpan(0, Offset));
            bytes.CopyTo(destination[4..]);
            return 4 + bytes.Length;
        }

        public Errors ReadFrom(ReadOnlySpan<byte> source, out int read)
        {
            read = 0;
            if (source.Length < 4) return Errors.InvalidOperation;

            var offset = MemoryMarshal.Read<int>(source);
            if (offset < 0 || offset > _freeList.Length || source.Length < 4 + offset * sizeof(int))
                return Errors.InvalidOperation;

            var bytes = MemoryMarshal.AsBytes(_freeList.AsSpan(0, offset));
            source.Slice(4, bytes.Length).CopyTo(bytes);
            Offset = offset;
            read = 4 + bytes.Length;
            return Errors.None;
        }

        public void Add(int index)
        {
            if (Offset < _freeList.Length) _freeList[Offset++] = index;
        }

        public int Remove()
        {
            if (Offset > 0) return _freeList[--Offset];
            return -1;
        }
    }
}