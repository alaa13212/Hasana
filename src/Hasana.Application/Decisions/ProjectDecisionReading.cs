namespace Hasana.Application.Decisions;

/// <summary>How a Decision is read: the decider's <paramref name="Words" /> as the reader sees them, and the projects they may read, whose Recorded decisions "Superseded by" may name.</summary>
public readonly record struct ProjectDecisionReading(string Words, IReadOnlySet<long> ReadableProjectIds);
