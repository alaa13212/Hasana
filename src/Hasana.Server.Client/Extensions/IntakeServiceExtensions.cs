using Hasana.Application.Intake;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;

namespace Hasana.Server.Client.Extensions;

public static class IntakeServiceExtensions
{
    /// <summary>The Intakes of the teams the person leads or dispatches for, each team's below it included once; null when there are none.</summary>
    public static async Task<IReadOnlyList<IntakeGroup>?> GetTriagedAsync(this IIntakeService intake, ITeamService teamService, CancellationToken cancellationToken)
    {
        IReadOnlyList<TeamSummary> teams = (await teamService.GetTeamsAsync(cancellationToken)).ListInUse();
        HashSet<long> triaged = teams.Where(team => team.Rights.Has(TeamRight.Dispatch)).Select(team => team.Id).ToHashSet();
        if (triaged.Count == 0)
            return null;

        List<IntakeGroup> groups = [];
        foreach (long teamId in triaged.Where(id => teams.First(team => team.Id == id).ParentId is not { } parent || !triaged.Contains(parent)))
            groups.AddRange(await intake.GetIntakeAsync(new IntakeQuery { TeamId = teamId }, cancellationToken));

        return groups.DistinctBy(group => group.TeamId).ToList();
    }
}
