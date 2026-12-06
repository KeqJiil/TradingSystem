namespace Matcher.Core;

internal sealed class IndexOrder
{
    private readonly Entry[] _entries;

    public IndexOrder(int capacity = 20000)
    {
        _entries = new Entry[capacity];
        Array.Fill(_entries, new Entry());
    }

    public int Get(Guid key)
    {
        var index = (uint)key.GetHashCode() % _entries.Length;

        var entry = _entries[index++];

        if (entry.Slot == -1)
            return -1;

        if (entry.Key == key)
            return entry.Slot;

        while (true)
        {
            index %= _entries.Length;
            
            ref var e = ref _entries[index++];
            if (e.Slot == -1) return -1;
            if (e.Key == key) return e.Slot;
        }
    }

    public int Set(Guid key, int slot)
    {
        var index = (uint)key.GetHashCode() % _entries.Length;

        var entry = _entries[index];

        if (entry.Key == key) return -1;

        if (entry.Slot == -1)
        {
            _entries[index] = new Entry { Key = key, Slot = slot };
            return 0;
        }

        while (true)
        {
            var nextEntry = _entries[index];

            if (nextEntry.Key == key) return -1;

            if (nextEntry.Slot == -1)
            {
                _entries[index] = new Entry { Key = key, Slot = slot };
                return 0;
            }
            
            index = (index + 1) % _entries.Length;
        }
    }

    public int Remove(Guid key)
    {
        var index = (uint)key.GetHashCode() % _entries.Length;

        var entry = _entries[index];
        if (entry.Slot == -1)
            return -1;

        if (entry.Key == key)
        {
            _entries[index] = new Entry();
            return 0;
        }

        for (var i = index + 1; i < _entries.Length; i++)
        {
            if (_entries[i].Slot == -1)
                return -1;

            if (_entries[i].Key == key)
            {
                _entries[i] = new Entry();
                return 0;
            }
        }

        return -1;
    }

    private struct Entry()
    {
        public Guid Key;
        public int Slot = -1;
    }
}