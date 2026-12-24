using Hasana.Application.Projects;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;

namespace Hasana.Server.Client.Extensions;

public static class ProjectServiceExtensions
{
    /// <summary>The projects, by name, that are not archived and that the person may add tasks to, as the rights <paramref name="teams" /> answers say.</summary>
    public static async Task<IReadOnlyList<ProjectSummary>> GetWorkedProjectsAsync(this IProjectService projects, ITeamService teams)
    {
        HashSet<long> workedIds = (await teams.GetTeamsAsync(CancellationToken.None)).Teams.Where(team => team.Rights.Has(TeamRight.WorkOnProjects)).Select(team => team.Id).ToHashSet();
        return (await projects.GetActiveProjectsAsync(CancellationToken.None)).Where(project => workedIds.Contains(project.TeamId)).ToList();
    }
}
