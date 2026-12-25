namespace Hasana.Domain.Tasks;

/// <summary>A change of one task that its maker may still undo, with the notices it still holds.</summary>
public abstract class UndoableChangeBase : ITaskScoped
{
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public long Id { get; set; }

    /// <summary>What the maker names the change by to undo it, shared by every change made in the same action.</summary>
    public Guid Token { get; set; }

    public long TaskId { get; set; }

    /// <summary>The id of the person who made the change, who may undo it.</summary>
    public long ActorId { get; set; }

    /// <summary>When the change can no longer be undone.</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>The ids of the activity entries the change recorded.</summary>
    public long[] ActivityIds { get; set; } = [];

    /// <summary>Whether the change's notices wait until its maker has closed the offer to undo it.</summary>
    public bool IsNoticeHeld { get; set; }

    /// <summary>What the change and the Rules it set off have in common; null when it was saved alone.</summary>
    public Guid? CauseId { get; set; }

    public TaskItem Task { get; set; } = null!;
}
