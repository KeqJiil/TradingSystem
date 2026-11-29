namespace Matcher.Core.Books;

internal sealed class OrderBook
{
    public BookSide Bids { get; } = new(false);
    public BookSide Asks { get; } = new(true);
}