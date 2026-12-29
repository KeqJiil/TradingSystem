using System.Diagnostics;
using System.Net.Sockets;
using Matcher.Core.Enums;
using Matcher.Core.Events;
using Matcher.Protocols;
using Xunit;
using static Matcher.Tests.MatcherLoopTests;

namespace Matcher.Tests;

public sealed class MatcherProcessTests : IDisposable
{
    private readonly string _socketName = $"{Guid.NewGuid():N}"[..8] + ".sock";
    private readonly List<Process> _processes = [];

    [Fact]
    public async Task Process_KilledAfterSnapshot_RestoredProcessContinuesLikeOriginal()
    {
        var after = Frame(Message(MessageType.Commands, Order(OrderSide.Sell), Order(OrderSide.Sell)));
        byte[] snapshot;
        List<(MessageType Type, byte[] Body)> original;

        var killed = StartMatcher();
        var (stream, reader, reply) = await ConnectAsync(killed, Frame(Message(MessageType.Start, ValidStart)));
        await using (stream)
        {
            Assert.Equal(MessageType.Ready, Assert.Single(reply).Type);
            Send(stream, reader, Frame(Message(MessageType.Commands, Order(OrderSide.Buy), Order(OrderSide.Buy))));
            snapshot = Assert.Single(Send(stream, reader, Frame(Message<byte>(MessageType.TakeSnapshot)))).Body;
            original = Send(stream, reader, after);

            killed.Kill();
            await killed.WaitForExitAsync();
        }

        var restored = StartMatcher();
        (stream, reader, reply) = await ConnectAsync(restored, Frame(Message(MessageType.Restore, snapshot)));
        await using (stream)
        {
            Assert.Equal(MessageType.Ready, Assert.Single(reply).Type);
            Assert.Contains(Events(original), e => e.EventKind == EventKind.Filled);
            Assert.Equal(Events(original), Events(Send(stream, reader, after)));
        }

        Assert.Equal(0, await ExitCodeAsync(restored));
    }

    [Fact]
    public async Task Process_InvalidMessage_RepliesErrorAndExitsWithOne()
    {
        var matcher = StartMatcher();
        var (stream, _, reply) = await ConnectAsync(matcher, Frame(Message((MessageType)55, 1)));
        await using var _ = stream;

        Assert.Equal(MessageType.Error, Assert.Single(reply).Type);
        Assert.Equal(1, await ExitCodeAsync(matcher));
    }

    public void Dispose()
    {
        foreach (var process in _processes)
        {
            if (!process.HasExited) process.Kill();
            process.WaitForExit();
            process.Dispose();
        }

        File.Delete(Path.Combine(AppContext.BaseDirectory, _socketName));
    }

    private Process StartMatcher()
    {
        var process = Process.Start(new ProcessStartInfo("dotnet", "Matcher.dll")
        {
            WorkingDirectory = AppContext.BaseDirectory,
            Environment = { ["MATCHER_SOCKET"] = _socketName }
        })!;
        _processes.Add(process);
        return process;
    }

    private async Task<(NetworkStream Stream, FrameReader Reader, List<(MessageType Type, byte[] Body)> Reply)>
        ConnectAsync(Process matcher, byte[] firstFrame)
    {
        var path = Path.GetRelativePath(Environment.CurrentDirectory,
            Path.Combine(AppContext.BaseDirectory, _socketName));
        var deadline = Stopwatch.StartNew();

        while (true)
        {
            var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                await socket.ConnectAsync(new UnixDomainSocketEndPoint(path));
                var stream = new NetworkStream(socket, ownsSocket: true) { ReadTimeout = 5000 };
                var reader = new FrameReader(stream, MaxLength);
                stream.Write(firstFrame);
                return (stream, reader, ReadReply(reader) ?? throw new IOException("Connection closed"));
            }
            catch (Exception e) when (e is SocketException or IOException && !matcher.HasExited &&
                                      deadline.Elapsed < TimeSpan.FromSeconds(10))
            {
                socket.Dispose();
                await Task.Delay(20);
            }
        }
    }

    private static List<(MessageType Type, byte[] Body)> Send(NetworkStream stream, FrameReader reader, byte[] frame)
    {
        stream.Write(frame);
        return ReadReply(reader)!;
    }

    private static async Task<int> ExitCodeAsync(Process process)
    {
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        return process.ExitCode;
    }
}
