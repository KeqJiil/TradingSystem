namespace Matcher.Protocols;

public enum MessageType
{
    Start = 1,
    Restore = 2,
    Commands = 3,
    AddInstrument = 4,
    CloseInstrument = 5,
    OpenInstrument = 6,
    TakeSnapshot = 7,

    Ready = 101,
    Events = 102,
    Snapshot = 103,
    Error = 104,
    InstrumentPosition = 105,
    InstrumentClosed = 106,
    End = 107
}
