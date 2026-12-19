using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Reads the Related tasks of a task as its pane lists them.</summary>
internal interface IRelatedTaskViews
{
    /// <summary>The tasks related to <paramref name="taskId" /> as the caller sees them, who may change the task when <paramref name="canChange" />.</summary>
    Task<RelatedTasksView> ReadAsync(long taskId, bool canChange, CancellationToken cancellationToken);
}
