namespace Matcher.Core.Books;

internal sealed class BookSide
{
    private const int MaxLevels = 100_000;

    public PriceLevel[] Levels { get; } = new PriceLevel[MaxLevels];
    public int Count { get; set; } = 0;
}