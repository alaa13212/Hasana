using Hasana.Domain.Import;
using Hasana.Domain.Teams;

namespace Hasana.Application.Import;

/// <summary>A Goal team row: an Asana team with goals and the Hasana team they go to, null while its projects and its name lead to none and no workspace admin chose.</summary>
public sealed record GoalTeamMappingRow(long GoalTeamId, string Name, long? TeamId, string? TeamName) : ITeamMappingRow
{
    long ITeamMappingRow.Id => GoalTeamId;

    bool ITeamMappingRow.IsUnavailable => false;

    /// <summary>The row <paramref name="row" />, whose goals go to <paramref name="team" />.</summary>
    public static GoalTeamMappingRow From(AsanaGoalTeam row, Team? team) => new(row.Id, row.Name, team?.Id, team?.Name);
}
