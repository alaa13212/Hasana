using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;

namespace Hasana.Server.Client.Extensions;

public static class ProjectServiceExtensions
{
    /// <summary>The named sections of the project with <paramref name="projectId" />, after no section; only no section when the person may not read them.</summary>
    public static async Task<IReadOnlyList<SectionView>> GetSectionChoicesAsync(this IProjectService projects, long projectId, CancellationToken cancellationToken)
    {
        try
        {
            ProjectDetail project = await projects.GetProjectAsync(new ProjectQuery { ProjectId = projectId }, cancellationToken);
            return [SectionView.None, .. project.Sections.Where(section => section.Id is not null)];
        }
        catch (RefusedException)
        {
            return [SectionView.None];
        }
    }

    /// <summary>The projects, by name, that are not archived and that the person may add tasks to, as the rights <paramref name="teams" /> answers say.</summary>
    public static Task<IReadOnlyList<ProjectSummary>> GetWorkedProjectsAsync(this IProjectService projects, ITeamService teams) => projects.GetProjectsWithAsync(teams, TeamRight.WorkOnProjects);

    /// <summary>The projects, by name, that are not archived and over whose team the person has <paramref name="right" />, as <paramref name="teams" /> answers.</summary>
    public static async Task<IReadOnlyList<ProjectSummary>> GetProjectsWithAsync(this IProjectService projects, ITeamService teams, TeamRight right)
    {
        HashSet<long> teamIds = (await teams.GetTeamsAsync(CancellationToken.None)).ListInUse().Where(team => team.Rights.Has(right)).Select(team => team.Id).ToHashSet();
        return (await projects.GetActiveProjectsAsync(CancellationToken.None)).Where(project => teamIds.Contains(project.TeamId)).ToList();
    }
}
