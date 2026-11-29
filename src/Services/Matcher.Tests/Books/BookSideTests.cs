using Matcher.Core.Books;
using Matcher.Core.Enums;
using Xunit;

namespace Matcher.Tests.Books;

public class BookSideTests
{
    [Fact]
    public void AddLevel_EmptyAsks_InsertsAtZero()
    {
        var bookSide = new BookSide(true);
        var priceLevel = new PriceLevel(1, 10, -1, -1);
        bookSide.AddLevel(in priceLevel, out _);

        Assert.False(bookSide.IsEmpty);
        Assert.Equal(priceLevel, bookSide.Peek());
    }

    [Fact]
    public void AddLevel_AsksNewBest_AppendsToEnd()
    {
        var bookSide = new BookSide(true);
        var priceLevel = new PriceLevel(100, 10, -1, -1);
        var bestPriceLevel = new PriceLevel(10, 20, -1, -1);
        bookSide.AddLevel(in priceLevel, out _);
        bookSide.AddLevel(in bestPriceLevel, out _);

        Assert.Equal(bestPriceLevel, bookSide.Peek());
        Assert.Equal(new long[] { 10, 100 }, DrainPrices(bookSide));
    }

    [Fact]
    public void AddLevel_AsksMiddlePrice_InsertsInOrder()
    {
        var bookSide = new BookSide(true);

        var priceLevel = new PriceLevel(100, 10, -1, -1);
        var bestPriceLevel = new PriceLevel(10, 20, -1, -1);
        var middlePriceLevel = new PriceLevel(50, 30, -1, -1);

        bookSide.AddLevel(in priceLevel, out _);
        bookSide.AddLevel(in bestPriceLevel, out _);
        bookSide.AddLevel(in middlePriceLevel, out var idx);

        Assert.Equal(1, idx);
        Assert.Equal(new long[] { 10, 50, 100 }, DrainPrices(bookSide));
    }

    [Fact]
    public void AddLevel_AsksNewWorst_InsertsAtZero()
    {
        var bookSide = new BookSide(true);

        var priceLevel = new PriceLevel(100, 10, -1, -1);
        var worstPriceLevel = new PriceLevel(100000, 20, -1, -1);

        bookSide.AddLevel(in priceLevel, out _);
        bookSide.AddLevel(in worstPriceLevel, out var idx);

        Assert.Equal(0, idx);
        Assert.Equal(new long[] { 100, 100000 }, DrainPrices(bookSide));
    }

    [Fact]
    public void AddLevel_AsksExistingPrice_ReturnsExistingIndex()
    {
        var bookSide = new BookSide(true);

        var priceLevel = new PriceLevel(100, 10, -1, -1);
        var existingPriceLevel = new PriceLevel(100, 20, -1, -1);

        bookSide.AddLevel(in priceLevel, out var idx);
        bookSide.AddLevel(in existingPriceLevel, out var idx2);

        Assert.Equal(idx2, idx);
        Assert.Equal(10, bookSide.Peek().Quantity);
        Assert.Equal(new long[] { 100 }, DrainPrices(bookSide));
    }

    [Fact]
    public void AddLevel_EmptyBids_InsertsAtZero()
    {
        var bookSide = new BookSide(false);

        var priceLevel = new PriceLevel(100, 10, -1, -1);

        bookSide.AddLevel(in priceLevel, out var idx);

        Assert.Equal(0, idx);
    }

    [Fact]
    public void AddLevel_BidsNewBest_AppendsToEnd()
    {
        var bookSide = new BookSide(false);

        var priceLevel = new PriceLevel(100, 10, -1, -1);
        var bestPriceLevel = new PriceLevel(200, 20, -1, -1);

        bookSide.AddLevel(in priceLevel, out _);
        bookSide.AddLevel(in bestPriceLevel, out var idx);

        Assert.Equal(1, idx);
        Assert.Equal(new long[] { 200, 100 }, DrainPrices(bookSide));
    }

    [Fact]
    public void AddLevel_BidsMiddlePrice_InsertsInOrder()
    {
        var bookSide = new BookSide(false);

        var priceLevel = new PriceLevel(100, 10, -1, -1);
        var bestPriceLevel = new PriceLevel(200, 20, -1, - 1);
        var middlePriceLevel = new PriceLevel(150, 30, -1, -1);

        bookSide.AddLevel(in priceLevel, out _);
        bookSide.AddLevel(in bestPriceLevel, out _);
        bookSide.AddLevel(in middlePriceLevel, out var idx);

        Assert.Equal(1, idx);
        Assert.Equal(new long[] { 200, 150, 100 }, DrainPrices(bookSide));
    }

    [Fact]
    public void AddLevel_BidsNewWorst_InsertsAtZero()
    {
        var bookSide = new BookSide(false);

        var priceLevel = new PriceLevel(100, 10, -1, -1);
        var worstPriceLevel = new PriceLevel(10, 20, -1, -1);

        bookSide.AddLevel(in priceLevel, out _);
        bookSide.AddLevel(in worstPriceLevel, out var idx);

        Assert.Equal(0, idx);
        Assert.Equal(new long[] { 100, 10 }, DrainPrices(bookSide));
    }

    [Fact]
    public void AddLevel_BidsExistingPrice_ReturnsExistingIndex()
    {
        var bookSide = new BookSide(false);

        var priceLevel = new PriceLevel(100, 10, -1, -1);
        var existingPriceLevel = new PriceLevel(100, 20, -1, -1);

        bookSide.AddLevel(in priceLevel, out var idx);
        bookSide.AddLevel(in existingPriceLevel, out var idx2);

        Assert.Equal(idx2, idx);
        Assert.Equal(10, bookSide.Peek().Quantity);
        Assert.Equal(new long[] { 100 }, DrainPrices(bookSide));
    }

    [Fact]
    public void AddLevel_SideFull_ReturnsCapacityExceeded()
    {
        var capacity = 10;
        var bookSide = new BookSide(true, capacity);

        for (int i = 0; i < capacity; i++)
        {
            var priceLevel = new PriceLevel(100 + i, 10, -1, -1);
            bookSide.AddLevel(in priceLevel, out _);
        }

        var extraPriceLevel = new PriceLevel(200, 20, -1, -1);
        var result = bookSide.AddLevel(in extraPriceLevel, out var idx);

        Assert.Equal(-1, idx);
        Assert.Equal(Errors.CapacityExceeded, result);
    }

    [Fact]
    public void AddLevel_SideFullExistingPrice_ReturnsExistingIndex()
    {
        var capacity = 10;
        var bookSide = new BookSide(true, capacity);

        for (int i = 0; i < capacity; i++)
        {
            var priceLevel = new PriceLevel(100 + i, 10, -1, -1);
            bookSide.AddLevel(in priceLevel, out _);
        }

        var existingPriceLevel = new PriceLevel(104, 20, -1, -1);
        var result = bookSide.AddLevel(in existingPriceLevel, out var idx);

        Assert.Equal(5, idx);
        Assert.Equal(Errors.None, result);
    }

    [Fact]
    public void IsEmpty_NewSide_ReturnsTrue()
    {
        var bookSide = new BookSide(true);
        Assert.True(bookSide.IsEmpty);
    }

    [Fact]
    public void Peek_AsksWithLevels_ReturnsLowestPrice()
    {
        var bookSide = new BookSide(true);

        var priceLevel1 = new PriceLevel(100, 10, -1, -1);
        var priceLevel2 = new PriceLevel(50, 20, -1, -1);
        var priceLevel3 = new PriceLevel(75, 30, -1, -1);
        bookSide.AddLevel(in priceLevel1, out _);
        bookSide.AddLevel(in priceLevel2, out _);
        bookSide.AddLevel(in priceLevel3, out _);

        Assert.Equal(priceLevel2, bookSide.Peek());
    }

    [Fact]
    public void Peek_BidsWithLevels_ReturnsHighestPrice()
    {
        var bookSide = new BookSide(false);

        var priceLevel1 = new PriceLevel(100, 10, -1, -1);
        var priceLevel2 = new PriceLevel(200, 20, -1, -1);
        var priceLevel3 = new PriceLevel(150, 30, -1, -1);
        bookSide.AddLevel(in priceLevel1, out _);
        bookSide.AddLevel(in priceLevel2, out _);
        bookSide.AddLevel(in priceLevel3, out _);

        Assert.Equal(priceLevel2, bookSide.Peek());
    }

    [Fact]
    public void Peek_ModifyThroughRef_ChangesStoredLevel()
    {
        var bookSide = new BookSide(true);

        var priceLevel = new PriceLevel(100, 10, -1, -1);
        bookSide.AddLevel(in priceLevel, out _);

        ref var levelRef = ref bookSide.Peek();
        levelRef.Quantity = 20;

        Assert.Equal(20, bookSide.Peek().Quantity);
    }

    [Fact]
    public void PopLevel_WithLevels_RemovesBest()
    {
        var bookSide = new BookSide(true);

        var priceLevel1 = new PriceLevel(100, 10, -1, -1);
        var priceLevel2 = new PriceLevel(50, 20, -1, -1);
        var priceLevel3 = new PriceLevel(75, 30, -1, -1);
        bookSide.AddLevel(in priceLevel1, out _);
        bookSide.AddLevel(in priceLevel2, out _);
        bookSide.AddLevel(in priceLevel3, out _);

        var result = bookSide.PopLevel();

        Assert.Equal(Errors.None, result);
        Assert.Equal(priceLevel3, bookSide.Peek());
    }

    [Fact]
    public void PopLevel_LastLevel_SideBecomesEmpty()
    {
        var bookSide = new BookSide(true);

        var priceLevel = new PriceLevel(100, 10, -1, -1);
        bookSide.AddLevel(in priceLevel, out _);

        bookSide.PopLevel();

        Assert.True(bookSide.IsEmpty);
    }

    [Fact]
    public void PopLevel_EmptySide_ReturnsInvalidOperation()
    {
        var bookSide = new BookSide(true);

        var result = bookSide.PopLevel();

        Assert.Equal(Errors.InvalidOperation, result);
    }

    private static long[] DrainPrices(BookSide bookSide)
    {
        var prices = new List<long>();
        while (!bookSide.IsEmpty)
        {
            prices.Add(bookSide.Peek().Price);
            bookSide.PopLevel();
        }

        return prices.ToArray();
    }
}
