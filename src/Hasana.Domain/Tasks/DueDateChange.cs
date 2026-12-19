namespace Hasana.Domain.Tasks;

/// <summary>What changing or accepting a task's Due date did, with the move of the Start date that went along.</summary>
public readonly record struct DueDateChange(DateOnly? From, DateOnly? To, bool DidPassRequested, bool ShouldTellRequester)
{
    /// <summary>How the Start date moved along with the Due date.</summary>
    public DateMove Start { get; init; }
}
