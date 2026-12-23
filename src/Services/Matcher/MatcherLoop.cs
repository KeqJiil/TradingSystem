using Matcher.Core;
using Matcher.Core.Commands;
using Matcher.Protocols;

namespace Matcher;

internal sealed class MatcherLoop(Stream input, Stream output, int readerMaxLength, int writerMaxLength)
{
    private readonly FrameReader _reader = new(input, readerMaxLength);
    private readonly FrameWriter _writer = new(output, writerMaxLength);
    private MatchingEngine? _matchingEngine;
    private const int ProtocolVersion = 1;
    private const int MaxCommands = 1000;

    public int Run()
    {
        while (_reader.TryRead(out var body))
        {
            var messageReader = new MessageReader(body);

            while (messageReader.TryRead(out var message, out _))
                if (!ProcessMessage(message)) return 1;

            if (messageReader.IsCorrupted)
            {
                Fail(ErrorCode.InvalidLength);
                return 1;
            }

            _writer.Flush();
        }

        if (!_reader.IsCorrupted) return 0;

        Fail(ErrorCode.InvalidLength);
        return 1;
    }

    private bool ProcessMessage(in Message message)
    {
        return message.Header.Type switch
        {
            MessageType.Start => ProcessStart(message),
            MessageType.Commands => ProcessCommand(message),
            _ => Fail(ErrorCode.UnexpectedMessage)
        };
    }

    private bool ProcessCommand(in Message message)
    {
        if (!Check()) return false;

        var isRead = message.TryReadMany<IncomingEvent>(out var messages);
        if (!isRead) return Fail(ErrorCode.UnexpectedMessage);

        foreach (var command in messages)
        {
            var res = _matchingEngine!.Process(command);
            if (res.Length == 0) return Fail(ErrorCode.MatcherCoreError);
            
            foreach (var @event in res)
            {
                var writerRes = _writer.TryWrite(MessageType.Events, @event);
                if (!writerRes) return Fail(ErrorCode.MatcherError);
            }
        }
        
        return true;
    }

    private bool ProcessStart(in Message message)
    {
        if (_matchingEngine is not null) return Fail(ErrorCode.UnexpectedMessage);
        if (!message.TryRead<StartMessage>(out var start)) return Fail(ErrorCode.InvalidLength);
        if (start.Version != ProtocolVersion) return Fail(ErrorCode.VersionMismatch);

        _matchingEngine = new MatchingEngine(start.PoolCapacity, start.MaxLevels, start.MaxInstruments);
        return _writer.TryWrite(MessageType.Ready, new ReadyMessage(MaxCommands));
    }
    
    private bool Check()
    {
        if (_matchingEngine is null)
        {
            var res =
                Fail(ErrorCode.EngineIsNotCreated);
            return res;
        }

        return true;
    }

    private bool Fail(ErrorCode code)
    {
        _writer.TryWrite(MessageType.Error, new ErrorMessage(code));
        _writer.Flush();
        return false;
    }
}