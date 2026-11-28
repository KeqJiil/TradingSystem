using Matcher.Core.Books;

namespace Matcher.Core;

internal sealed class OrderPool
{
    private const int Capacity = 10_000;

    private readonly RestingOrder[] _orders = new RestingOrder[Capacity];
    private int _count;
    private FreeList _freeList = new();

    public int Rent(in RestingOrder order)
    {
        if (_count == Capacity && _freeList.Offset == 0) return -1;

        if (_count != Capacity)
        {
            _orders[_count] = order;
            return _count++;
        }

        var index = _freeList.Remove();
        if (index != -1)
        {
            _orders[index] = order;
            return index;
        }

        return -1;
    }

    public int Return(ref int index)
    {
        if (index < 0 || index >= _count) return -1;

        _freeList.Add(index);
        index = -1;

        return 0;
    }

    private struct FreeList()
    {
        public int Offset = 0;
        private readonly int[] _freeList = new int[Capacity];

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