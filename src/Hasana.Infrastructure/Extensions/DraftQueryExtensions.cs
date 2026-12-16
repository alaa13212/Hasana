using Hasana.Application.Drafts;
using Hasana.Domain.Drafts;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for queries over drafts.</summary>
internal static class DraftQueryExtensions
{
    /// <summary>The one draft of <paramref name="authorId" /> that <paramref name="named" /> names.</summary>
    public static IQueryable<Draft> Of(this IQueryable<Draft> drafts, long authorId, DraftQuery named) =>
        drafts.Where(draft => draft.AuthorId == authorId && draft.TaskId == named.TaskId && draft.Kind == named.Kind);
}
