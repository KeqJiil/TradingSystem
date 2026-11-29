using Matcher.Core.Enums;

namespace Matcher.Core.Books;

internal sealed class OrderBook
{
    public BookSide Bids { get; } = new(false);
    public BookSide Asks { get; } = new(true);

    public Errors Apply(in RestingOrder order)
    {
        return Errors.None;
    }
}