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
        await using (var stream = await ConnectAsync(killed))
        {
            var reader = new FrameReader(stream, MaxLength);
            Assert.Equal(MessageType.Ready, Send(stream, reader, Frame(Message(MessageType.Start, ValidStart)))[0].Type);
            Send(stream, reader, Frame(Message(MessageType.Commands, Order(OrderSide.Buy), Order(OrderSide.Buy))));
            snapshot = Assert.Single(Send(stream, reader, Frame(Message<byte>(MessageType.TakeSnapshot)))).Body;
            original = Send(stream, reader, after);

            killed.Kill();
            await killed.WaitForExitAsync();
        }

        var restored = StartMatcher();
        await using (var stream = await ConnectAsync(restored))
        {
            var reader = new FrameReader(stream, MaxLength);
            Assert.Equal(MessageType.Ready, Send(stream, reader, Frame(Message(MessageType.Restore, snapshot)))[0].Type);
            Assert.Contains(Events(original), e => e.EventKind == EventKind.Filled);
            Assert.Equal(Events(original), Events(Send(stream, reader, after)));
        }

        Assert.Equal(0, await ExitCodeAsync(restored));
    }

    [Fact]
    public async Task Process_InvalidMessage_RepliesErrorAndExitsWithOne()
    {
        var matcher = StartMatcher();
        await using var stream = await ConnectAsync(matcher);

        var reply = Send(stream, new FrameReader(stream, MaxLength), Frame(Message((MessageType)55, 1)));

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

    private async Task<NetworkStream> ConnectAsync(Process matcher)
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
                return new NetworkStream(socket, ownsSocket: true) { ReadTimeout = 5000 };
            }
            catch (SocketException) when (!matcher.HasExited && deadline.Elapsed < TimeSpan.FromSeconds(10))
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
