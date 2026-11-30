namespace Matcher.Core.Books;

internal struct PriceLevel(long price, int quantity, int head, int tail)
{
    public long Price { get; } = price;
    public int Quantity { get; set; } = quantity;
    public int Head { get; set; } = head;
    public int Tail { get; set; } = tail;
}