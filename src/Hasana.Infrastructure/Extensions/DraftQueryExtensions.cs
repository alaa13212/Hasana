using Hasana.Domain.Drafts;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for queries over drafts.</summary>
internal static class DraftQueryExtensions
{
    /// <summary>The one draft of <paramref name="authorId" /> on the task with <paramref name="taskId" />.</summary>
    public static IQueryable<Draft> Of(this IQueryable<Draft> drafts, long authorId, long taskId) =>
        drafts.Where(draft => draft.AuthorId == authorId && draft.TaskId == taskId);
}
