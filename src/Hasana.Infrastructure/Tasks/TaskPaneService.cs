using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Drafts;
using Hasana.Application.Extensions;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Drafts;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Changes;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskPaneService(
    ITaskService tasks,
    IReviewService reviews,
    ITagService tags,
    IProjectService projects,
    ITeamService teams,
    IRecordedDecisionService recordedDecisions,
    ICommentService comments,
    ITaskActivityService activity,
    IDraftService drafts,
    ISharedReads reads) : ITaskPaneService
{
    public Task<TaskPaneReading> GetPaneAsync(TaskPaneQuery query, CancellationToken cancellationToken) => reads.ReadTogetherAsync(async () =>
    {
        long taskId = query.TaskId;
        TaskDetail task = await tasks.GetTaskAsync(taskId, cancellationToken);
        TaskTagQuery tagQuery = new() { TaskId = taskId, OpenedFromProjectId = query.OpenedFromProjectId };
        return new TaskPaneReading
        {
            Task = task,
            Parent = task.ParentId is { } parentId ? await ReadAsync(true, () => tasks.GetTaskAsync(parentId, cancellationToken)) : null,
            SubtaskRights = await ReadAsync(task.Subtasks.Count > 0, () => tasks.GetRowRightsAsync(TaskRowRightsQuery.OfSubtasks(task), cancellationToken)),
            Assignable = await ReadAsync(task.CanAssign, () => tasks.GetAssignableAsync(taskId, cancellationToken)),
            Destinations = await ReadAsync(task.CanAssign || task.CanReturn, () => tasks.GetDestinationsAsync(taskId, cancellationToken)),
            RecentAssignees = await ReadAsync(task.CanAssign, () => tasks.GetRecentAssigneesAsync(taskId, false, cancellationToken)),
            RequestOptions = await ReadAsync(IsAskingOffered(task), () => reviews.GetRequestOptionsAsync(taskId, cancellationToken)),
            TagChoices = await ReadAsync(task.CanEdit, () => tags.GetTaskTagChoicesAsync(tagQuery, cancellationToken)),
            Projects = await ReadAsync(task.CanAddToProject, () => projects.GetActiveProjectsAsync(cancellationToken)),
            Teams = await ReadAsync(task.CanAddToProject, () => teams.GetTeamsAsync(cancellationToken)),
            RecordedDecisions = await ReadAsync(true, () => recordedDecisions.GetForTaskAsync(taskId, cancellationToken)),
            Comments = await ReadAsync(true, () => comments.GetCommentsAsync(taskId, cancellationToken)),
            Activity = await ReadAsync(true, () => activity.GetLatestActivityAsync(taskId, cancellationToken)),
            Draft = await ReadAsync(true, () => drafts.GetDraftAsync(DraftPlace.OfComment(taskId), cancellationToken)),
        };
    });

    /// <summary>Whether the task shows the caller a way to ask for an approval, or to change one asked for.</summary>
    private static bool IsAskingOffered(TaskDetail task) =>
        (task.CanEdit && !task.Status.IsClosed())
        || task.Review is { CanChange: true }
        || (task.DecisionRequests ?? []).Any(decision => decision.IsOpen && (decision.CanChange || decision.CanAskAgain));

    /// <summary>What <paramref name="read" /> answers; null when it is not <paramref name="isShown" /> or is refused.</summary>
    private static async Task<T?> ReadAsync<T>(bool isShown, Func<Task<T>> read) where T : class
    {
        if (!isShown)
            return null;

        try
        {
            return await read();
        }
        catch (RefusedException)
        {
            return null;
        }
    }
}
