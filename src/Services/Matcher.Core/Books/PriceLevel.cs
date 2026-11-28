namespace Matcher.Core.Books;

internal struct PriceLevel(long price, int quantity, int next, int previous)
{
    public long Price { get; } = price;
    public int Quantity { get; set; } = quantity;
    public int Next { get; set; } = next;
    public int Previous { get; set; } = previous;
}