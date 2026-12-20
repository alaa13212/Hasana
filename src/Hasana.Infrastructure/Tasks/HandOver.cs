namespace Hasana.Infrastructure.Tasks;

/// <summary>Tasks, and with them their subtasks, that pass from one owning project to another.</summary>
internal readonly record struct HandOver(long FromProjectId, long ToProjectId, IReadOnlyList<long> TaskIds)
{
    /// <summary>Who a change the hand-over makes is recorded as, for a job, which has no session; null within a request.</summary>
    public long? JobActorId { get; init; }
}
