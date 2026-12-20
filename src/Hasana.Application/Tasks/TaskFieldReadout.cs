using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What is read beside a field of the project <paramref name="ProjectId" /> to show it on a task: the task's value, null for none.</summary>
/// <param name="ProjectName">The project's name when the task lives in more than one, to tell its fields apart; otherwise null.</param>
public readonly record struct TaskFieldReadout(TaskFieldValue? Value, long ProjectId, string? ProjectName);
