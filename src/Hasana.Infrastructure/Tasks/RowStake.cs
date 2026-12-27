namespace Hasana.Infrastructure.Tasks;

/// <summary>What of a task in a list decides what the reader may do to it: its Requester, the teams that own and have it, and whether it is or could be a Milestone.</summary>
internal sealed record RowStake(long Id, long? RequesterId, long OwningTeamId, long? AssigneeTeamId, bool CanBeMilestone)
{
    /// <summary>The team that assigns the task.</summary>
    public long AssigningTeamId => AssigneeTeamId ?? OwningTeamId;
}
