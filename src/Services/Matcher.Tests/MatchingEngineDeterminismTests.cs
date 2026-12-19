using Matcher.Core;
using Matcher.Core.Commands;
using Matcher.Core.Enums;
using Matcher.Core.Events;
using Xunit;

namespace Matcher.Tests;

public class MatchingEngineDeterminismTests
{
    private const int CommandCount = 100_000;

    [Fact]
    public void Process_SameCommandStream_ProducesIdenticalEvents()
    {
        var commands = Generate(CommandCount);

        var first = RunAll(CreateEngine(), commands);
        var second = RunAll(CreateEngine(), commands);

        Assert.Equal(first.Count, second.Count);
        for (var i = 0; i < first.Count; i++)
            Assert.True(first[i].SequenceEqual(second[i]), $"command {i}");
    }

    [Fact]
    public void Process_GeneratedStream_CoversAllEventKinds()
    {
        var events = RunAll(CreateEngine(), Generate(CommandCount)).SelectMany(e => e).ToList();

        (EventKind Kind, Reason Reason)[] required =
        [
            (EventKind.Accepted, Reason.None),
            (EventKind.Filled, Reason.None),
            (EventKind.Canceled, Reason.IocRemainder),
            (EventKind.Canceled, Reason.NoLiquidity),
            (EventKind.Canceled, Reason.SelfTrade),
            (EventKind.Canceled, Reason.UserRequested),
            (EventKind.Canceled, Reason.CapacityExceeded),
            (EventKind.Rejected, Reason.FokNotFilled),
            (EventKind.Rejected, Reason.DuplicateOrderId),
            (EventKind.Rejected, Reason.InvalidPrice),
            (EventKind.Rejected, Reason.InvalidQuantity),
            (EventKind.Rejected, Reason.UnknownInstrument),
            (EventKind.Rejected, Reason.CapacityExceeded),
            (EventKind.Rejected, Reason.InvalidTimeInForce),
            (EventKind.CancelRejected, Reason.NotFound)
        ];

        var missing = required
            .Where(r => !events.Any(e => e.EventKind == r.Kind && e.Reason == r.Reason))
            .Select(r => $"{r.Kind}+{r.Reason}")
            .ToArray();

        Assert.True(missing.Length == 0, $"missing: {string.Join(", ", missing)}");
    }

    private static MatchingEngine CreateEngine() =>
        new(poolCapacity: 200, maxLevels: 100, maxInstruments: 2, maxLevelsByStock: [100, 3]);

    private static List<MatcherEvent[]> RunAll(MatchingEngine engine, IncomingEvent[] commands)
    {
        var result = new List<MatcherEvent[]>(commands.Length);
        foreach (var cmd in commands)
            result.Add(engine.Process(cmd).ToArray());
        return result;
    }

    internal static IncomingEvent[] Generate(int count)
    {
        var rnd = new Random(42);
        var users = new Guid[5];
        for (var i = 0; i < users.Length; i++) users[i] = NextGuid(rnd);

        var placed = new List<Guid>();
        var commands = new IncomingEvent[count];
        var invalidCounter = 0;

        for (var i = 0; i < count; i++)
        {
            var roll = rnd.Next(100);
            var side = rnd.Next(2) == 0 ? OrderSide.Buy : OrderSide.Sell;
            var stock = rnd.Next(2);
            var price = (side == OrderSide.Buy ? 990L : 995L) + rnd.Next(16);
            var quantity = 1 + rnd.Next(20);
            var user = users[rnd.Next(users.Length)];

            IncomingEvent cmd;
            if (roll < 55)
            {
                cmd = Place(NextGuid(rnd), user, i, price, stock, quantity, OrderType.Limit, side, TimeInForce.Gtc);
                placed.Add(cmd.OrderId);
            }
            else if (roll < 65)
            {
                cmd = Place(NextGuid(rnd), user, i, price, stock, quantity, OrderType.Limit, side, TimeInForce.Ioc);
                placed.Add(cmd.OrderId);
            }
            else if (roll < 71)
            {
                cmd = Place(NextGuid(rnd), user, i, price, stock, quantity, OrderType.Limit, side, TimeInForce.Fok);
                placed.Add(cmd.OrderId);
            }
            else if (roll < 81)
            {
                cmd = Place(NextGuid(rnd), user, i, 0, stock, quantity, OrderType.Market, side, TimeInForce.Ioc);
            }
            else if (roll < 94)
            {
                var id = placed.Count == 0 ? NextGuid(rnd) : placed[rnd.Next(placed.Count)];
                cmd = new IncomingEvent(id, user, i, 0, 0, 0, OrderType.Limit, OrderSide.Buy, TimeInForce.Gtc,
                    IncomingEventKind.CancelRequest);
            }
            else if (roll < 97)
            {
                var id = placed.Count == 0 ? NextGuid(rnd) : placed[placed.Count - 1 - rnd.Next(Math.Min(20, placed.Count))];
                cmd = Place(id, user, i, price, stock, quantity, OrderType.Limit, side, TimeInForce.Gtc);
            }
            else
            {
                cmd = (invalidCounter++ % 4) switch
                {
                    0 => Place(NextGuid(rnd), user, i, 0, stock, quantity, OrderType.Limit, side, TimeInForce.Gtc),
                    1 => Place(NextGuid(rnd), user, i, price, stock, 0, OrderType.Limit, side, TimeInForce.Gtc),
                    2 => Place(NextGuid(rnd), user, i, price, 2, quantity, OrderType.Limit, side, TimeInForce.Gtc),
                    _ => Place(NextGuid(rnd), user, i, 0, stock, quantity, OrderType.Market, side, TimeInForce.Gtc)
                };
            }

            commands[i] = cmd;
        }

        return commands;
    }

    private static IncomingEvent Place(Guid id, Guid user, long offset, long price, int stock, int quantity,
        OrderType type, OrderSide side, TimeInForce tif) =>
        new(id, user, offset, price, stock, quantity, type, side, tif, IncomingEventKind.PlaceOrderRequest);

    private static Guid NextGuid(Random rnd)
    {
        var bytes = new byte[16];
        rnd.NextBytes(bytes);
        return new Guid(bytes);
    }
}
