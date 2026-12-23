using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>What a task undo offer shares across Date changes, their shifts, assignment changes and status changes: the token that undoes them, its maker, when it expires and whether notices wait.</summary>
/// <param name="ActorId">The id of the person who made the change and may undo it; null when no person did.</param>
internal readonly record struct DateChangeTicket(Guid Token, long? ActorId, DateTimeOffset ExpiresAt, bool IsNoticeHeld)
{
    /// <summary>How long a task change can be undone.</summary>
    public static readonly TimeSpan UNDO_LIFETIME = TimeSpan.FromMinutes(5);

    /// <summary>A Date change of the task with <paramref name="taskId" /> under this ticket, its moves yet to be filled in.</summary>
    public DateChange ChangeOf(long taskId) => new() { Token = Token, TaskId = taskId, ActorId = ActorId, ExpiresAt = ExpiresAt, IsNoticeHeld = IsNoticeHeld };
}
