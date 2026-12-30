namespace Hasana.Domain.Tasks;

/// <summary>What changing or accepting a task's Due date did, with the move of the Start date and the Repeat that went along.</summary>
public readonly record struct DueDateChange(DateOnly? From, DateOnly? To, bool DidPassRequested, bool ShouldTellRequester) : IDueDateConcern
{
    /// <summary>How the Due date moved.</summary>
    public DateMove Due => new(From, To);

    /// <summary>How the Start date moved along with the Due date.</summary>
    public DateMove Start { get; init; }

    /// <summary>Whether clearing the Due date stopped the task's Repeat.</summary>
    public bool DidStopRepeat { get; init; }
}
