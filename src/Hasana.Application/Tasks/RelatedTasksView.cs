using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>
///     The tasks related to a task, open ones with a Due date first, then open ones without, then completed ones, then those the reader may not read;
///     <c>CompletedCount</c> of <c>ReadableCount</c> are completed, counting only those the reader may read.
/// </summary>
public sealed record RelatedTasksView(IReadOnlyList<RelatedTaskView> Items, int CompletedCount, int ReadableCount)
{
    /// <summary>No related tasks.</summary>
    public static RelatedTasksView None { get; } = new([], 0, 0);

    /// <summary>The related tasks <paramref name="items" />, counting those of <paramref name="readable" />, the ones the reader may read.</summary>
    public static RelatedTasksView From(IReadOnlyList<RelatedTaskView> items, IReadOnlyCollection<TaskItem> readable) =>
        new(items, readable.Count(task => task.IsClosed), readable.Count);

    /// <summary>These with <paramref name="added" /> at the end.</summary>
    public RelatedTasksView With(RelatedTaskView added) => Holding([.. Items, added]);

    /// <summary>These without the one related through the link with <paramref name="linkId" />.</summary>
    public RelatedTasksView Without(long linkId) => Holding(Items.Where(item => item.LinkId != linkId).ToList());

    private static RelatedTasksView Holding(IReadOnlyList<RelatedTaskView> items) =>
        new(items, items.Count(item => item.Status?.IsClosed() == true), items.Count(item => !item.IsPrivate));
}
