using Matcher.Core.Enums;

namespace Matcher.Core.Books;

internal sealed class BookSide(bool asks)
{
    private const int MaxLevels = 10_000;
    
    private readonly PriceLevel[] _levels = new PriceLevel[MaxLevels];
    private int _count;
    
    public bool IsEmpty => _count == 0;
    
    public Errors AddLevel(in PriceLevel level, out int index)
    {
        index = -1;
        
        if (_count >= MaxLevels)
        {
            return Errors.CapacityExceeded;
        }

        var currentLevel = _count - 1;
        
        while (currentLevel > -1 && ComparePrice(_levels[currentLevel], level, asks))
        {
            currentLevel--;
        }
        
        if (currentLevel > -1 && _levels[currentLevel].Price == level.Price)
        {
            index = currentLevel;
            return Errors.None;
        }
        
        var insertAt = currentLevel + 1;
        
        _levels.AsSpan(insertAt, _count - insertAt).CopyTo(_levels.AsSpan(insertAt + 1, _count - insertAt));
        _levels[insertAt] = level;
        
        _count++;

        index = insertAt;
        
        return Errors.None;
    }
    
    public Errors PopLevel()
    {
        if (_count <= 0)
        {
            return Errors.InvalidOperation;
        }

        _count--;
        return Errors.None;
    }
    
    public ref PriceLevel Peek()
    {
        return ref _levels[_count - 1];
    }
    
    private static bool ComparePrice(in PriceLevel left, in PriceLevel right, bool asks)
    {
        return asks ? left.Price < right.Price : left.Price > right.Price;
    }
}