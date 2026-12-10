namespace Hasana.Application.Teams;

/// <summary>What placing a team elsewhere in the tree asks: the team and its new parent.</summary>
public sealed class MoveTeamForm
{
    public long TeamId { get; set; }

    /// <summary>The id of the team it goes under; null for the top of the tree.</summary>
    public long? ParentId { get; set; }
}
