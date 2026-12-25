namespace Hasana.Application.Changes;

/// <summary>Who saved something last and when.</summary>
public sealed record LastSave(string Name, DateTimeOffset At);
