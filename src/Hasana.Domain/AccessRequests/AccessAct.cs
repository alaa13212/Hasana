namespace Hasana.Domain.AccessRequests;

/// <summary>Who asked for or answered an Access request, and when.</summary>
public readonly record struct AccessAct(long PersonId, DateTimeOffset At);
