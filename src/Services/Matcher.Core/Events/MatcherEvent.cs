namespace Matcher.Core.Events;

public readonly record struct MatcherEvent(
    Guid OrderId,
    Guid CounterOrderId,
    long Price,
    int Quantity,
    ushort TradeIndex,
    EventKind EventKind,
    Reason Reason)
{
    public static MatcherEvent Filled(
        Guid orderId,
        Guid counterOrderId,
        long price,
        int quantity,
        ushort tradeIndex)
    {
        return new MatcherEvent(
            orderId,
            counterOrderId,
            price,
            quantity,
            tradeIndex,
            EventKind.Filled,
            Reason.None);
    }

    public static MatcherEvent Canceled(
        Guid orderId,
        Reason reason)
    {
        return new MatcherEvent(
            orderId,
            Guid.Empty,
            0,
            0,
            0,
            EventKind.Canceled,
            reason);
    }
};