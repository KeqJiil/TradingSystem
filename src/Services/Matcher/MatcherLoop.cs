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
        if (!isRead) return Fail(ErrorCode.InvalidLength);

        foreach (var command in messages)
        {
            var res = _matchingEngine!.Process(command);

            var writeRes = WriteMatcherEvents(res);
            if (!writeRes) return false;
        }
        
        return true;
    }

    private bool ProcessStart(in Message message)
    {
        if (_matchingEngine is not null) return Fail(ErrorCode.UnexpectedMessage);
        if (!message.TryRead<StartMessage>(out var start)) return Fail(ErrorCode.InvalidLength);
        if (start.Version != ProtocolVersion) return Fail(ErrorCode.VersionMismatch);

        _matchingEngine = new MatchingEngine(start.PoolCapacity, start.MaxLevels, start.MaxInstruments);
        
        observer?.Start();
        return _writer.TryWrite(MessageType.Ready, new ReadyMessage(MaxCommands));
    }
    
    private bool ProcessRestore(in Message message)
    {
        if (_matchingEngine is not null) return Fail(ErrorCode.UnexpectedMessage);
        if (MatchingEngine.Restore(message.Body, out _matchingEngine) != Errors.None)
            return Fail(ErrorCode.InvalidSnapshot);

        observer?.Start();
        
        return _writer.TryWrite(MessageType.Ready, new ReadyMessage(MaxCommands));
    }

    private bool ProcessAddInstrument(in Message message)
    {
        if (!message.TryRead<int>(out var maxCapacity)) return Fail(ErrorCode.InvalidLength);
        if (!Check()) return false;
        
        observer?.EnterCold();
        try
        {
            var position = _matchingEngine!.AddInstrument(maxCapacity);
            return _writer.TryWrite(MessageType.InstrumentPosition, position) || Fail(ErrorCode.MatcherError);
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
        if (res != 0 || !_writer.TryWrite(MessageType.InstrumentClosed, pos)) return Fail(ErrorCode.MatcherCoreError);

        return WriteMatcherEvents(events);
    }

    private bool ProcessOpenInstrument(in Message message)
    {
        if (!message.TryRead<uint>(out var pos)) return Fail(ErrorCode.InvalidLength);
        if (!Check()) return false;
        var lastPos = _matchingEngine!.OpenInstrument(pos);
        
        var writerRes = _writer.TryWrite(MessageType.InstrumentPosition, lastPos);
        if (!writerRes) return Fail(ErrorCode.MatcherError);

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

    private bool WriteMatcherEvents(ReadOnlySpan<MatcherEvent> res)
    {
        foreach (var @event in res)
        {
            var writerRes = _writer.TryWrite(MessageType.Events, @event);
            if (!writerRes) return Fail(ErrorCode.MatcherError);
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