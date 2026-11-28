namespace Matcher.Core.Books;

internal sealed class OrderBook
{
    public BookSide Bids { get; } = new();
    public BookSide Asks { get; } = new();
}