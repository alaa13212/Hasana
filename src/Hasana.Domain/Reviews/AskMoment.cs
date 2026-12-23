using Hasana.Domain.Tasks;

namespace Hasana.Domain.Reviews;

/// <summary>The task whose asks are noted, and when, with whether they arrive with an import.</summary>
public readonly record struct AskMoment(TaskItem Task, DateTimeOffset At, bool IsFromImport = false);
