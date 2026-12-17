using Matcher.Core.Enums;

namespace Matcher.Core.Books;

internal struct RestingOrder(
    Guid orderId,
    Guid userId,
    long price,
    int remaining,
    OrderSide side,
    int stockIndex,
    TimeInForce tif)
{
    public Guid OrderId { get; } = orderId;
    public Guid UserId { get; } = userId;
    public long Price { get; } = price;
    private int _remaining = remaining;
    public int Next { get; set; } = -1;
    public int Prev { get; set; } = -1;
    public int StockIndex { get; } = stockIndex;
    public OrderSide Side { get; } = side;
    public TimeInForce Tif { get; } = tif;

    public int Remaining => _remaining;

    public Errors Reduce(int quantity)
    {
        if (quantity <= 0 || quantity > _remaining) return Errors.InvalidOperation;

        _remaining -= quantity;

        return Errors.None;
    }
}