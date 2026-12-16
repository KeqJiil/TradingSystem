namespace Matcher.Core.Events;

public readonly record struct MatcherEvent(
    Guid OrderId,
    Guid CounterOrderId,
    long Price,
    int Quantity,
    int TradeIndex,
    EventKind EventKind,
    Reason Reason)
{
    public static MatcherEvent Filled(
        Guid orderId,
        Guid counterOrderId,
        long price,
        int quantity,
        int tradeIndex)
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

    public static MatcherEvent Rejected(
        Guid orderId,
        Reason reason)
    {
        return new MatcherEvent(
            orderId,
            Guid.Empty,
            0,
            0,
            0,
            EventKind.Rejected,
            reason);
    }

    public static MatcherEvent Accepted(
        Guid orderId)
    {
        return new MatcherEvent(
            orderId,
            Guid.Empty,
            0,
            0,
            0,
            EventKind.Accepted,
            Reason.None);
    }

    public static MatcherEvent CancelRejected(
        Guid orderId, Reason reason)
    {
        return new MatcherEvent(
            orderId,
            Guid.Empty,
            0,
            0,
            0,
            EventKind.CancelRejected,
            reason);
    }

    public static MatcherEvent Expired(
        Guid orderId)
    {
        return new MatcherEvent(orderId, Guid.Empty, 0, 0, 0, EventKind.Expired, Reason.None);
    }
};