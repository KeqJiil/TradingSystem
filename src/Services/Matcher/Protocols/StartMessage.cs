namespace Matcher.Protocols;

public readonly record struct StartMessage(int Version, int PoolCapacity, int MaxLevels, int MaxInstruments);
