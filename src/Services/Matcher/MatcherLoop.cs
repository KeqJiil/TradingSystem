using System.Runtime.InteropServices;
using Matcher.Core;
using Matcher.Core.Commands;
using Matcher.Core.Enums;
using Matcher.Core.Events;
using Matcher.Protocols;

namespace Matcher;

internal sealed class MatcherLoop(Stream input, Stream output, int readerMaxLength, int writerMaxLength, MemoryObserver? observer = null)
{
    private readonly FrameReader _reader = new(input, readerMaxLength);
    private readonly FrameWriter _writer = new(output, writerMaxLength);
    private MatchingEngine? _matchingEngine;
    private const int ProtocolVersion = 1;
    private const int MaxCommands = 1000;
    private int _eventsCount;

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

            _writer.Write(MessageType.End, new EndMessage(_eventsCount));
            _writer.Flush();
            _eventsCount = 0;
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
            MessageType.Restore => ProcessRestore(message),
            MessageType.AddInstrument => ProcessAddInstrument(message),
            MessageType.CloseInstrument => ProcessCloseInstrument(message),
            MessageType.OpenInstrument => ProcessOpenInstrument(message),
            MessageType.TakeSnapshot => ProcessTakeSnapshot(message),
            _ => Fail(ErrorCode.UnknownMessageType)
        };
    }

    private bool ProcessCommand(in Message message)
    {
        if (!Check()) return false;

        var isRead = message.TryReadMany<IncomingEvent>(out var messages);
        if (!isRead || messages.Length > MaxCommands) return Fail(ErrorCode.InvalidLength);

        foreach (var command in messages)
        {
            var res = _matchingEngine!.Process(command);

            WriteMatcherEvents(res);
        }
        
        return true;
    }

    private bool ProcessStart(in Message message)
    {
        if (_matchingEngine is not null) return Fail(ErrorCode.UnexpectedMessage);
        if (!message.TryRead<StartMessage>(out var start)) return Fail(ErrorCode.InvalidLength);
        if (start.Version != ProtocolVersion) return Fail(ErrorCode.VersionMismatch);
        if (start.PoolCapacity <= 0 || start.MaxLevels <= 0 || start.MaxInstruments < 0)
            return Fail(ErrorCode.InvalidStart);

        _matchingEngine = new MatchingEngine(start.PoolCapacity, start.MaxLevels, start.MaxInstruments);
        
        observer?.Start();
        _writer.Write(MessageType.Ready, new ReadyMessage(MaxCommands));
        return true;
    }
    
    private bool ProcessRestore(in Message message)
    {
        if (_matchingEngine is not null) return Fail(ErrorCode.UnexpectedMessage);
        if (MatchingEngine.Restore(message.Body, out _matchingEngine) != Errors.None)
            return Fail(ErrorCode.InvalidSnapshot);

        observer?.Start();
        
        _writer.Write(MessageType.Ready, new ReadyMessage(MaxCommands));
        return true;
    }

    private bool ProcessAddInstrument(in Message message)
    {
        if (!message.TryRead<int>(out var maxCapacity)) return Fail(ErrorCode.InvalidLength);
        if (!Check()) return false;
        
        observer?.EnterCold();
        try
        {
            var position = _matchingEngine!.AddInstrument(maxCapacity);
            _writer.Write(MessageType.InstrumentPosition, position);
            return true;
        }
        finally
        {
            observer?.ExitCold();
        }
        
    }

    private bool ProcessCloseInstrument(in Message message)
    {
        if (!message.TryRead<uint>(out var pos)) return Fail(ErrorCode.InvalidLength);
        if (!Check()) return false;
        
        var res = _matchingEngine!.CloseInstrument(pos, out var events);
        if (res != 0) return Fail(ErrorCode.MatcherCoreError);
        _writer.Write(MessageType.InstrumentClosed, pos);

        WriteMatcherEvents(events);
        return true;
    }

    private bool ProcessOpenInstrument(in Message message)
    {
        if (!message.TryRead<uint>(out var pos)) return Fail(ErrorCode.InvalidLength);
        if (!Check()) return false;
        
        var lastPos = _matchingEngine!.OpenInstrument(pos);
        if (lastPos == -1) return Fail(ErrorCode.InvalidPosition);
        
        _writer.Write(MessageType.InstrumentPosition, pos);

        return true;
    }

    private unsafe bool ProcessTakeSnapshot(in Message message)
    {
        if (!Check()) return false;

        var size = _matchingEngine!.SnapshotSize;
        var ptr = NativeMemory.Alloc((nuint)size);
        try
        {
            var span = new Span<byte>(ptr, size);
            var written = _matchingEngine.GetSnapshot(span);
            return _writer.TryWriteFrame(MessageType.Snapshot, span[..written]) || Fail(ErrorCode.UnexpectedMessage);
        }
        finally
        {
            NativeMemory.Free(ptr);
        }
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

    private void WriteMatcherEvents(ReadOnlySpan<MatcherEvent> events)
    {
        foreach (var @event in events) _writer.Write(MessageType.Events, @event);
        _eventsCount += events.Length;
    }

    private bool Fail(ErrorCode code)
    {
        _writer.Write(MessageType.Error, new ErrorMessage(code));
        _writer.Flush();
        return false;
    }
}