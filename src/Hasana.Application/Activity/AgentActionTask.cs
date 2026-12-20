namespace Hasana.Application.Activity;

/// <summary>The task an agent acted on, as the caller sees it.</summary>
/// <param name="ProjectId">The project whose page shows the task to the caller, or null when no readable project page does.</param>
public readonly record struct AgentActionTask(long Id, string Name, long? ProjectId);
