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

    private struct FreeList(int capacity)
    {
        public int Offset = 0;
        private readonly int[] _freeList = new int[capacity];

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