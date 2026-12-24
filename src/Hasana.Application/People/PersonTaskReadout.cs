namespace Hasana.Application.People;

/// <summary>What a person's page reads beside a task: the project whose page shows it and its name, both null when the reader may read none that lists it, whether the reader may change the task, and how many of its subtasks they may read.</summary>
public sealed record PersonTaskReadout(long? ProjectId, string? ProjectName, bool CanChange, int SubtaskCount);
