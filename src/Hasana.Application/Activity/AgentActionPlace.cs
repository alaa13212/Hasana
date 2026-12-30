namespace Hasana.Application.Activity;

/// <summary>Where an agent acted, as the caller sees it.</summary>
/// <param name="TaskId">The task it acted on; null when it acted on the project itself.</param>
/// <param name="ProjectId">The project it acted on, or whose page shows the task to the caller; null when no readable project page does.</param>
public readonly record struct AgentActionPlace(long? TaskId, string? TaskName, long? ProjectId, string? ProjectName);
