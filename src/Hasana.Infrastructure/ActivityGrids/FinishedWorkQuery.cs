namespace Hasana.Infrastructure.ActivityGrids;

/// <summary>The work whose finishing is read, and the time it is read over.</summary>
internal readonly record struct FinishedWorkQuery(HeldWork Work, FinishedWorkSpan Span);
