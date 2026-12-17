using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Matcher.Core.Enums;

namespace Matcher.Core;

internal sealed class IndexOrder
{
    private readonly Entry[] _entries;
    private int _count;
    private readonly uint _mask;
    private readonly int _maxCapacity;

    public IndexOrder(int poolCapacity = 10000)
    {
        _maxCapacity = poolCapacity;
        _entries = new Entry[BitOperations.RoundUpToPowerOf2((uint)poolCapacity * 2)];
        _mask = (uint)(_entries.Length - 1);
        Array.Fill(_entries, new Entry());
    }

    public int Get(Guid key)
    {
        var index = (uint)key.GetHashCode() & _mask;

        var entry = _entries[index++];

        if (entry.Slot == -1)
            return -1;

        if (entry.Key == key)
            return entry.Slot;

        while (true)
        {
            index &= _mask;

            ref var e = ref _entries[index++];
            if (e.Slot == -1) return -1;
            if (e.Key == key) return e.Slot;
        }
    }

    public int Set(Guid key, int slot)
    {
        if (_count >= _maxCapacity) FailFast.Fatal("IndexOrder is full");

        var index = (uint)key.GetHashCode() & _mask;

        var entry = _entries[index];

        if (entry.Key == key) return -1;

        if (entry.Slot == -1)
        {
            _entries[index] = new Entry { Key = key, Slot = slot };
            _count++;
            return 0;
        }

        while (true)
        {
            var nextEntry = _entries[index];

            if (nextEntry.Key == key) return -1;

            if (nextEntry.Slot == -1)
            {
                _entries[index] = new Entry { Key = key, Slot = slot };
                _count++;
                return 0;
            }

            index = (index + 1) & _mask;
        }
    }

    public int Remove(Guid key)
    {
        var index = (uint)key.GetHashCode() & _mask;

        var entry = _entries[index];
        if (entry.Slot == -1)
            return -1;

        if (entry.Key == key)
        {
            MoveTail(index);
            _count--;
            return 0;
        }

        while (true)
        {
            if (_entries[index].Slot == -1)
                return -1;

            if (_entries[index].Key == key)
            {
                MoveTail(index);
                _count--;
                return 0;
            }

            index = (index + 1) & _mask;
        }
    }

    public int CellOf(Guid key)
    {
        var index = (uint)key.GetHashCode() & _mask;

        var entry = _entries[index];

        if (entry.Slot == -1)
            return -1;

        if (entry.Key == key)
            return (int)index;

        index++;

        while (true)
        {
            index &= _mask;

            ref var e = ref _entries[index];
            if (e.Slot == -1) return -1;
            if (e.Key == key) return (int)index;
            index++;
        }
    }

    private void MoveTail(uint @for)
    {
        var write = @for++;
        
        while (true)
        {
            if (@for >= _entries.Length) @for &= _mask;
            
            if (_entries[@for].Slot == -1) break;
            var hashcode = _entries[@for].Key.GetHashCode();
            if (!InsideRange((uint)hashcode & _mask, @for, write))
            {
                @for++;
                continue;
            }

            _entries[write] = _entries[@for];
            write = @for;
            @for++;
        }

        _entries[write] = new Entry();
    }

    private bool InsideRange(uint home, uint current, uint write)
    {
        if (home <= current) return write >= home && write < current; 
        return write >= home || write < current;
    }

    public int SnapshotSize => 8 + Unsafe.SizeOf<Entry>() * _entries.Length;

    public int WriteTo(Span<byte> destination)
    {
        MemoryMarshal.Write(destination, _count);
        MemoryMarshal.Write(destination[4..], _maxCapacity);
        
        var bytes = MemoryMarshal.AsBytes(_entries.AsSpan());
        bytes.CopyTo(destination[8..]);
        return bytes.Length + 8;
    }

    public Errors ReadFrom(ReadOnlySpan<byte> source, out int read)
    {
        read = 0;
        if (source.Length < 8) return Errors.InvalidOperation;
        
        var count = MemoryMarshal.Read<int>(source);
        var maxCapacity = MemoryMarshal.Read<int>(source[4..]);
        if (maxCapacity != _maxCapacity || count < 0 || count > _maxCapacity) return Errors.InvalidOperation;

        var entries = MemoryMarshal.AsBytes(_entries.AsSpan());
        if (source.Length < 8 + entries.Length) return Errors.InvalidOperation;
        
        source.Slice(8, entries.Length).CopyTo(entries);

        var occupied = 0;
        foreach (ref readonly var entry in _entries.AsSpan())
            if (entry.Slot != -1) occupied++;
        if (occupied != count) return Errors.InvalidOperation;

        _count = count;
        read = 8 + entries.Length;
        return Errors.None;
    }

    private struct Entry()
    {
        public Guid Key;
        public int Slot = -1;
    }
}