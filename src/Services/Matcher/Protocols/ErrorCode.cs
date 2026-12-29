namespace Matcher.Protocols;

public enum ErrorCode
{
    VersionMismatch = 1,
    UnknownMessageType = 2,
    InvalidLength = 3,
    InvalidSnapshot = 4,
    EngineIsNotCreated = 5,
    UnexpectedMessage = 6,
    MatcherError = 7,
    MatcherCoreError = 8,
    InvalidPosition = 9,
    InvalidStart = 10
}