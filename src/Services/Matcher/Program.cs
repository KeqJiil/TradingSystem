using System.Net.Sockets;
using Matcher;

var path = Environment.GetEnvironmentVariable("MATCHER_SOCKET")
           ?? throw new InvalidOperationException("MATCHER_SOCKET is not set");
var readerMaxLength = ReadInt("MATCHER_READER_MAX_LENGTH", 64 * 1024 * 1024);
var writerMaxLength = ReadInt("MATCHER_WRITER_MAX_LENGTH", 16 * 1024 * 1024);

static int ReadInt(string name, int defaultValue) =>
    int.TryParse(Environment.GetEnvironmentVariable(name), out var value) ? value : defaultValue;

File.Delete(path);

using var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
listener.Bind(new UnixDomainSocketEndPoint(path));
listener.Listen(1);

using var client = listener.Accept();
using var stream = new NetworkStream(client);

var observer = new MemoryObserver();

try
{
    return new MatcherLoop(stream, stream, readerMaxLength, writerMaxLength, observer).Run();
}
catch (IOException)
{
    return 1;
}