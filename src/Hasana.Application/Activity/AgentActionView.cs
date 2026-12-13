using Hasana.Application.People;

namespace Hasana.Application.Activity;

/// <summary>Something an agent of a person did to a task.</summary>
/// <param name="ProjectId">The project whose page shows the task to the caller, or null when no readable project page does.</param>
/// <param name="Change">The entry of the task's activity history, or null when the agent commented.</param>
public sealed record AgentActionView(long TaskId, string TaskName, long? ProjectId, PersonSummary Actor, DateTimeOffset At, ActivityView? Change = null);
