using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A project's task and milestone progress at one moment, subtasks not counted.</summary>
/// <param name="LateTaskCount">How many of the open tasks are late.</param>
[Owned]
public sealed record ProgressSnapshot(int TaskCount, int CompletedTaskCount, int MilestoneCount, int ReachedMilestoneCount, int LateTaskCount);
