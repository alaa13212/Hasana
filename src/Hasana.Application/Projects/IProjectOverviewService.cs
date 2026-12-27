using Hasana.Application.Activity;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.RemoteService;

namespace Hasana.Application.Projects;

[RemoteService]
public interface IProjectOverviewService
{
    /// <summary>What a project's Overview tab shows; refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task<ProjectOverview> GetOverviewAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>One page of a project's Project activity, newest first; refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task<ActivityPage<ProjectActivityView>> GetActivityAsync(ProjectActivityQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     Changes the Project description, over whatever it says now; whoever works on the owning team's projects may. Refuses with
    ///     <see cref="Refusal.ProjectChangeNotAllowed" />. Whoever it newly mentions is told once the caller leaves the text or some minutes after they last
    ///     saved it.
    /// </summary>
    Task<SavedDescription> DescribeProjectAsync(ProjectDescriptionForm form, CancellationToken cancellationToken);

    /// <summary>Tells those the caller put into the Project description and that it still mentions; nothing when there are none.</summary>
    Task LeaveProjectDescriptionAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>
    ///     What a description change of a project added and removed, as <see cref="ITaskActivityService.GetDescriptionChangesAsync" /> shows it; refuses with
    ///     <see cref="Refusal.UnknownProject" /> and with <see cref="Refusal.UnknownDescriptionChange" /> when the project no longer has that change.
    /// </summary>
    Task<DescriptionDiff> GetDescriptionChangesAsync(long projectId, long revisionId, CancellationToken cancellationToken);
}
