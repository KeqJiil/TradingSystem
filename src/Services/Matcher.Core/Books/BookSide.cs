using Matcher.Core.Enums;

namespace Matcher.Core.Books;

internal sealed class BookSide(bool asks, int maxLevels = 10_000)
{
    private int _maxLevels = maxLevels;

    private readonly PriceLevel[] _levels = new PriceLevel[maxLevels];
    private int _count;

    public int Count => _count;
    public bool IsEmpty => _count == 0;

    public Errors AddLevel(in PriceLevel level, out int index)
    {
        index = -1;

        var currentLevel = _count - 1;

        while (currentLevel > -1 && ComparePrice(_levels[currentLevel], level, asks)) currentLevel--;

        if (currentLevel > -1 && _levels[currentLevel].Price == level.Price)
        {
            index = currentLevel;
            return Errors.None;
        }

        if (_count >= _maxLevels) return Errors.CapacityExceeded;

        var insertAt = currentLevel + 1;

        _levels.AsSpan(insertAt, _count - insertAt).CopyTo(_levels.AsSpan(insertAt + 1, _count - insertAt));
        _levels[insertAt] = level;

        _count++;

        index = insertAt;

        return Errors.None;
    }

    public Errors PopLevel()
    {
        if (_count <= 0) return Errors.InvalidOperation;

        _count--;
        return Errors.None;
    }

    public ref PriceLevel Peek()
    {
        return ref _levels[_count - 1];
    }

    public ref PriceLevel this[int index] => ref _levels[index];

    public Errors RemoveLevel(int level)
    {
        if (level < 0 || level >= _count) return Errors.InvalidOperation;

        _levels.AsSpan((level + 1).._count).CopyTo(_levels.AsSpan(level..));
        _count--;
        return Errors.None;
    }

    public Errors FindLevel(long price, out int index)
    {
        index = -1;

        if (_count == 0) return Errors.NotFound;

        var range = -1;
        var start = _count - 1;
        var prev = 0;

        while (true)
        {
            if (_levels[start].Price == price)
            {
                index = start;
                return Errors.None;
            }

            if ((asks && _levels[start].Price > price) || (!asks && _levels[start].Price < price)) break;

            range *= 2;
            prev = start;
            start += range;

            if (start < 0)
            {
                start = 0;
                break;
            }
        }

        return BinarySearch(_levels, price, start, prev, out index);
    }

    private Errors BinarySearch(PriceLevel[] arr, long target, int start, int end, out int idx)
    {
        var l = start;
        var r = end;
        idx = -1;

        while (l <= r)
        {
            var mid = l + (r - l) / 2;
            if (arr[mid].Price == target)
            {
                idx = mid;
                return Errors.None;
            }

            if (arr[mid].Price > target)
            {
                if (asks) l = mid + 1;
                else r = mid - 1;
            }
            else
            {
                if (asks) r = mid - 1;
                else l = mid + 1;
            }
        }

        return Errors.NotFound;
    }

    private static bool ComparePrice(in PriceLevel left, in PriceLevel right, bool asks)
    {
        return asks ? left.Price < right.Price : left.Price > right.Price;
    }
}