using Matcher.Core.Books;

namespace Matcher.Core;

internal sealed class OrderPool(int capacity = 1000)
{
    private int _capacity = capacity;
    private readonly RestingOrder[] _orders = new RestingOrder[capacity];
    private int _count;
    private FreeList _freeList = new(capacity);
    
    public ref RestingOrder Get(int slot) => ref _orders[slot];

    public int Rent(in RestingOrder order)
    {
        if (_count == _capacity && _freeList.Offset == 0) return -1;

        if (_count != _capacity)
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