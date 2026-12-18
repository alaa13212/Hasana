namespace Hasana.Application.MyWork;

/// <summary>A task past the triage target in the Intake of a team the person leads or dispatches for.</summary>
public sealed record TodayIntakeItem(long TaskId, string Name, long TeamId, string TeamName);
