using Hasana.Application.Reviews;

namespace Hasana.Application.Decisions;

/// <summary>How a Decision request on a task is read: as <paramref name="Review" /> reads it, and the projects the reader may read, whose Recorded decisions "Superseded by" may name.</summary>
public readonly record struct DecisionReading(ReviewReading Review, IReadOnlySet<long> ReadableProjectIds);
