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

    [Fact]
    public void RemoveLevel_Middle_KeepsOrder()
    {
        var bookSide = CreateSide(false, 100, 101, 102, 103, 104);

        var result = bookSide.RemoveLevel(2);

        Assert.Equal(Errors.None, result);
        Assert.Equal(4, bookSide.Count);
        Assert.Equal(new long[] { 104, 103, 101, 100 }, DrainPrices(bookSide));
    }

    [Fact]
    public void RemoveLevel_Bottom_KeepsOrder()
    {
        var bookSide = CreateSide(false, 100, 101, 102, 103, 104);

        var result = bookSide.RemoveLevel(0);

        Assert.Equal(Errors.None, result);
        Assert.Equal(4, bookSide.Count);
        Assert.Equal(new long[] { 104, 103, 102, 101 }, DrainPrices(bookSide));
    }

    [Fact]
    public void RemoveLevel_Top_NextBecomesBest()
    {
        var bookSide = CreateSide(false, 100, 101, 102, 103, 104);

        var result = bookSide.RemoveLevel(bookSide.Count - 1);

        Assert.Equal(Errors.None, result);
        Assert.Equal(4, bookSide.Count);
        Assert.Equal(103, bookSide.Peek().Price);
        Assert.Equal(new long[] { 103, 102, 101, 100 }, DrainPrices(bookSide));
    }

    [Fact]
    public void RemoveLevel_OnlyLevel_SideBecomesEmpty()
    {
        var bookSide = CreateSide(true, 100);

        var result = bookSide.RemoveLevel(0);

        Assert.Equal(Errors.None, result);
        Assert.True(bookSide.IsEmpty);
        Assert.Equal(0, bookSide.Count);
    }

    [Fact]
    public void RemoveLevel_IndexOutOfRange_ReturnsInvalidOperation()
    {
        var bookSide = CreateSide(true, 100, 101, 102);

        var negative = bookSide.RemoveLevel(-1);
        var atCount = bookSide.RemoveLevel(bookSide.Count);

        Assert.Equal(Errors.InvalidOperation, negative);
        Assert.Equal(Errors.InvalidOperation, atCount);
        Assert.Equal(3, bookSide.Count);
        Assert.Equal(new long[] { 100, 101, 102 }, DrainPrices(bookSide));
    }

    [Fact]
    public void FindLevel_AsksExistingPrice_ReturnsIndex()
    {
        var bookSide = CreateSide(true, 100, 101, 102, 103, 104);

        var result = bookSide.FindLevel(102, out var index);

        Assert.Equal(Errors.None, result);
        Assert.Equal(2, index);
        Assert.Equal(102, bookSide[index].Price);
    }

    [Fact]
    public void FindLevel_BidsExistingPrice_ReturnsIndex()
    {
        var bookSide = CreateSide(false, 100, 101, 102, 103, 104);

        var result = bookSide.FindLevel(103, out var index);

        Assert.Equal(Errors.None, result);
        Assert.Equal(3, index);
        Assert.Equal(103, bookSide[index].Price);
    }

    [Fact]
    public void FindLevel_TopLevel_ReturnsTopIndex()
    {
        var bookSide = CreateSide(true, 100, 101, 102, 103, 104);

        var result = bookSide.FindLevel(100, out var index);

        Assert.Equal(Errors.None, result);
        Assert.Equal(bookSide.Count - 1, index);
        Assert.Equal(100, bookSide[index].Price);
    }

    [Fact]
    public void FindLevel_BottomLevel_ReturnsZero()
    {
        var bookSide = CreateSide(true, 100, 101, 102, 103, 104, 105, 106, 107, 108, 109);

        var result = bookSide.FindLevel(109, out var index);

        Assert.Equal(Errors.None, result);
        Assert.Equal(0, index);
        Assert.Equal(109, bookSide[index].Price);
    }

    [Fact]
    public void FindLevel_OnlyLevel_ReturnsZero()
    {
        var bookSide = CreateSide(false, 100);

        var result = bookSide.FindLevel(100, out var index);

        Assert.Equal(Errors.None, result);
        Assert.Equal(0, index);
    }

    [Fact]
    public void FindLevel_PriceBetweenLevels_ReturnsNotFound()
    {
        var bookSide = CreateSide(true, 100, 110, 120, 130, 140);

        var result = bookSide.FindLevel(115, out var index);

        Assert.Equal(Errors.NotFound, result);
        Assert.Equal(-1, index);
    }

    [Fact]
    public void FindLevel_PriceBeyondBest_ReturnsNotFound()
    {
        var asks = CreateSide(true, 100, 101, 102, 103, 104);
        var bids = CreateSide(false, 100, 101, 102, 103, 104);

        var asksResult = asks.FindLevel(99, out var asksIndex);
        var bidsResult = bids.FindLevel(105, out var bidsIndex);

        Assert.Equal(Errors.NotFound, asksResult);
        Assert.Equal(-1, asksIndex);
        Assert.Equal(Errors.NotFound, bidsResult);
        Assert.Equal(-1, bidsIndex);
    }

    [Fact]
    public void FindLevel_PriceBeyondWorst_ReturnsNotFound()
    {
        var asks = CreateSide(true, 100, 101, 102, 103, 104, 105, 106, 107, 108, 109);
        var bids = CreateSide(false, 100, 101, 102, 103, 104, 105, 106, 107, 108, 109);

        var asksResult = asks.FindLevel(110, out var asksIndex);
        var bidsResult = bids.FindLevel(99, out var bidsIndex);

        Assert.Equal(Errors.NotFound, asksResult);
        Assert.Equal(-1, asksIndex);
        Assert.Equal(Errors.NotFound, bidsResult);
        Assert.Equal(-1, bidsIndex);
    }

    [Fact]
    public void FindLevel_EmptySide_ReturnsNotFound()
    {
        var bookSide = new BookSide(true);

        var result = bookSide.FindLevel(100, out var index);

        Assert.Equal(Errors.NotFound, result);
        Assert.Equal(-1, index);
    }

    [Fact]
    public void WriteTo_ThenReadFrom_RestoresLevels()
    {
        var source = CreateSnapshotSide(new PriceLevel(90, 5, 3, 7), new PriceLevel(100, 8, 1, 2));
        var buffer = new byte[source.SnapshotSize];
        var written = source.WriteTo(buffer);
        var target = new BookSide(true, 10);

        Assert.Equal(Errors.None, target.ReadFrom(buffer, out var read));

        Assert.Equal(written, read);
        Assert.Equal(Levels(source), Levels(target));
    }

    [Fact]
    public void ReadFrom_TrailingBytes_ReadsOnlyOwnPart()
    {
        var source = CreateSnapshotSide(new PriceLevel(90, 5, 3, 7), new PriceLevel(100, 8, 1, 2));
        var buffer = new byte[source.SnapshotSize + 64];
        var written = source.WriteTo(buffer);
        buffer.AsSpan(written).Fill(0xFF);
        var target = new BookSide(true, 10);

        Assert.Equal(Errors.None, target.ReadFrom(buffer, out var read));

        Assert.Equal(written, read);
        Assert.Equal(Levels(source), Levels(target));
    }

    [Fact]
    public void WriteTo_EmptySide_WritesOnlyCount()
    {
        var source = new BookSide(true, 10);
        var buffer = new byte[source.SnapshotSize];

        Assert.Equal(4, source.WriteTo(buffer));

        var target = new BookSide(true, 10);
        Assert.Equal(Errors.None, target.ReadFrom(buffer, out var read));
        Assert.Equal(4, read);
        Assert.True(target.IsEmpty);
    }

    [Fact]
    public void WriteTo_FullSide_FitsSnapshotSize()
    {
        var source = new BookSide(true, 3);
        foreach (var price in new long[] { 100, 101, 102 })
        {
            var level = new PriceLevel(price, 1, -1, -1);
            source.AddLevel(in level, out _);
        }

        var buffer = new byte[source.SnapshotSize];

        Assert.Equal(source.SnapshotSize, source.WriteTo(buffer));
    }

    [Fact]
    public void ReadFrom_IntoSideWithLevels_ReplacesThem()
    {
        var source = CreateSnapshotSide(new PriceLevel(100, 8, 1, 2));
        var buffer = new byte[source.SnapshotSize];
        source.WriteTo(buffer);
        var target = CreateSnapshotSide(new PriceLevel(50, 1, 0, 0), new PriceLevel(60, 1, 0, 0),
            new PriceLevel(70, 1, 0, 0));

        Assert.Equal(Errors.None, target.ReadFrom(buffer, out _));

        Assert.Equal(Levels(source), Levels(target));
    }

    [Fact]
    public void ReadFrom_RestoredAsks_KeepsPriceOrderOnAddLevel()
    {
        var source = CreateSnapshotSide(new PriceLevel(100, 1, -1, -1), new PriceLevel(90, 1, -1, -1));
        var buffer = new byte[source.SnapshotSize];
        source.WriteTo(buffer);
        var target = new BookSide(true, 10);
        Assert.Equal(Errors.None, target.ReadFrom(buffer, out _));
        var middle = new PriceLevel(95, 1, -1, -1);

        target.AddLevel(in middle, out _);

        Assert.Equal(new long[] { 90, 95, 100 }, DrainPrices(target));
    }

    [Fact]
    public void ReadFrom_CountAboveMaxLevels_ReturnsErrorAndKeepsSide()
    {
        var source = CreateSnapshotSide(new PriceLevel(90, 1, -1, -1), new PriceLevel(100, 1, -1, -1),
            new PriceLevel(110, 1, -1, -1));
        var buffer = new byte[source.SnapshotSize];
        source.WriteTo(buffer);
        var target = new BookSide(true, 2);

        Assert.Equal(Errors.InvalidOperation, target.ReadFrom(buffer, out var read));

        Assert.Equal(0, read);
        Assert.True(target.IsEmpty);
    }

    [Fact]
    public void ReadFrom_NegativeCount_ReturnsError()
    {
        var buffer = new byte[64];
        BitConverter.TryWriteBytes(buffer, -1);
        var target = new BookSide(true, 10);

        Assert.Equal(Errors.InvalidOperation, target.ReadFrom(buffer, out var read));

        Assert.Equal(0, read);
        Assert.True(target.IsEmpty);
    }

    [Fact]
    public void ReadFrom_TruncatedLevels_ReturnsError()
    {
        var source = CreateSnapshotSide(new PriceLevel(90, 1, -1, -1), new PriceLevel(100, 1, -1, -1));
        var buffer = new byte[source.SnapshotSize];
        var written = source.WriteTo(buffer);
        var target = new BookSide(true, 10);

        Assert.Equal(Errors.InvalidOperation, target.ReadFrom(buffer.AsSpan(0, written - 1), out var read));

        Assert.Equal(0, read);
        Assert.True(target.IsEmpty);
    }

    [Fact]
    public void ReadFrom_SourceShorterThanCountField_ReturnsError()
    {
        var target = new BookSide(true, 10);

        Assert.Equal(Errors.InvalidOperation, target.ReadFrom(new byte[3], out var read));

        Assert.Equal(0, read);
    }

    private static BookSide CreateSnapshotSide(params PriceLevel[] levels)
    {
        var bookSide = new BookSide(true, 10);
        foreach (var level in levels)
            bookSide.AddLevel(in level, out _);

        return bookSide;
    }

    private static PriceLevel[] Levels(BookSide bookSide)
    {
        var levels = new PriceLevel[bookSide.Count];
        for (var i = 0; i < levels.Length; i++)
            levels[i] = bookSide[i];

        return levels;
    }

    private static BookSide CreateSide(bool asks, params long[] prices)
    {
        var bookSide = new BookSide(asks);
        foreach (var price in prices)
        {
            var priceLevel = new PriceLevel(price, 10, -1, -1);
            bookSide.AddLevel(in priceLevel, out _);
        }

        return bookSide;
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
