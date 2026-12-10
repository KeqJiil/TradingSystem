using System.Numerics;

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
            if (write >= _entries.Length) write &= _mask;
            if (@for >= _entries.Length) @for &= _mask;
            
            if (_entries[@for].Slot == -1) break;
            if (((uint)_entries[@for].Key.GetHashCode() & _mask) == @for || !InsideRange((uint)_entries[@for].Key.GetHashCode() & _mask, @for, write))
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

    private struct Entry()
    {
        public Guid Key;
        public int Slot = -1;
    }
}