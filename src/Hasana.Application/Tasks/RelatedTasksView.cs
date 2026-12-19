namespace Hasana.Application.Tasks;

/// <summary>
///     The tasks related to a task, open ones with a Due date first, then open ones without, then completed ones, then those the reader may not read;
///     <c>CompletedCount</c> of <c>ReadableCount</c> are completed, counting only those the reader may read.
/// </summary>
public sealed record RelatedTasksView(IReadOnlyList<RelatedTaskView> Items, int CompletedCount, int ReadableCount)
{
    /// <summary>No related tasks.</summary>
    public static RelatedTasksView None { get; } = new([], 0, 0);
}
