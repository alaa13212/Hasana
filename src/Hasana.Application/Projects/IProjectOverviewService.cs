using Hasana.Application.Activity;
using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Projects;

[RemoteService]
public interface IProjectOverviewService
{
    /// <summary>What a project's Overview tab shows; refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task<ProjectOverview> GetOverviewAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>A project's whole Project activity, newest first; refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task<IReadOnlyList<ProjectActivityView>> GetActivityAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>
    ///     Changes the Project description; whoever works on the owning team's projects may. Refuses with <see cref="Refusal.ProjectChangeNotAllowed" />, and
    ///     with <see cref="Refusal.DescriptionChanged" /> when the description is no longer the one the form says the caller saw. Whoever the new
    ///     description mentions and the old did not is told.
    /// </summary>
    Task DescribeProjectAsync(ProjectDescriptionForm form, CancellationToken cancellationToken);

    /// <summary>The HTML of <paramref name="markdown" /> as a Project description shows it.</summary>
    Task<string> PreviewDescriptionAsync(string markdown, CancellationToken cancellationToken);

    /// <summary>
    ///     What a description change of a project added and removed, as <see cref="ITaskActivityService.GetDescriptionChangesAsync" /> shows it; refuses with
    ///     <see cref="Refusal.UnknownProject" /> and with <see cref="Refusal.UnknownDescriptionChange" /> when the project no longer has that change.
    /// </summary>
    Task<DescriptionDiff> GetDescriptionChangesAsync(long projectId, long revisionId, CancellationToken cancellationToken);
}
