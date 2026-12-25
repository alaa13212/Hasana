using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>An open task, with what says who may change its dates.</summary>
/// <param name="TeamName">The name of the team with <paramref name="TeamId" />, whose lead and Dispatchers may change them; null when the task is in no team and another project owns it.</param>
/// <param name="IsOfAnotherProject">Whether another project than the one shown owns it.</param>
public sealed record OpenTask(long Id, TaskDateStanding Standing, long TeamId, string? TeamName, bool IsOfAnotherProject)
{
    /// <summary>The date the Requester asked for; null for none.</summary>
    public DateOnly? RequestedDate { get; init; }

    /// <summary>The id of the Requester; null for none.</summary>
    public long? RequesterId { get; init; }

    /// <summary>Whether the task has a Repeat.</summary>
    public bool HasRepeat { get; init; }
}
