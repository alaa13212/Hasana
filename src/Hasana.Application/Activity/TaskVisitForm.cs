namespace Hasana.Application.Activity;

/// <summary>What asking how much of a task's activity the caller has seen sends, and noting more.</summary>
public sealed class TaskVisitForm
{
    public long TaskId { get; set; }

    /// <summary>When the latest entry they have seen by now was made; null to note nothing.</summary>
    public DateTimeOffset? SeenUntil { get; set; }
}
