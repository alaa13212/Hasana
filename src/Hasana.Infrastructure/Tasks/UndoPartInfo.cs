namespace Hasana.Infrastructure.Tasks;

/// <summary>The maker, expiry and affected tasks of one kind of undoable change under a shared token.</summary>
internal sealed record UndoPartInfo(long ActorId, DateTimeOffset ExpiresAt, IReadOnlyList<long> TaskIds)
{
    /// <summary>What the change and the Rules it set off have in common; null when it was saved alone.</summary>
    public Guid? CauseId { get; init; }
}
