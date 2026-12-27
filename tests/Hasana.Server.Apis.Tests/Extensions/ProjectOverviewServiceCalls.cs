using Hasana.Application.Activity;
using Hasana.Application.Projects;

namespace Hasana.Server.Apis.Tests.Extensions;

/// <summary>Reads a project's Project activity across its pages.</summary>
internal static class ProjectOverviewServiceCalls
{
    /// <summary>Every entry of the project's activity, newest first.</summary>
    public static async Task<IReadOnlyList<ProjectActivityView>> GetActivityAsync(this IProjectOverviewService overviews, long projectId, CancellationToken cancellationToken)
    {
        List<ProjectActivityView> read = new();
        bool hasMore = true;
        while (hasMore)
        {
            ProjectActivityPlace? before = read.Count == 0 ? null : new ProjectActivityPlace(read[^1].At, read[^1].Id);
            ActivityPage<ProjectActivityView> page = await overviews.GetActivityAsync(new ProjectActivityQuery { ProjectId = projectId, Before = before }, cancellationToken);
            read.AddRange(page.Items);
            hasMore = page.HasMore;
        }

        return read;
    }
}
