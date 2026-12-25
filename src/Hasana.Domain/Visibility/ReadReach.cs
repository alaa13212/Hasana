namespace Hasana.Domain.Visibility;

/// <summary>What lets a person read beyond what is Public: being a workspace admin, leading a team with none above, the teams they work on and those they lead or dispatch.</summary>
public sealed record ReadReach(bool IsWorkspaceAdmin, bool IsTopLead, IReadOnlyCollection<long> WorkedTeamIds, IReadOnlyCollection<long> DispatchedTeamIds)
{
    /// <summary>The ids of the tasks in their hands whoever has them now.</summary>
    public IReadOnlyCollection<long> HeldTaskIds { get; init; } = [];
}
