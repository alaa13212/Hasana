using Hasana.Domain.Drafts;
using Hasana.Infrastructure.Drafts;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for queries over drafts.</summary>
internal static class DraftQueryExtensions
{
    /// <summary>The one draft of <paramref name="authorId" /> in <paramref name="place" />.</summary>
    public static IQueryable<Draft> Of(this IQueryable<Draft> drafts, long authorId, DraftPlace place) =>
        drafts.Where(draft => draft.AuthorId == authorId).WherePart(DraftKindFacts.Of(place.Kind).ItemId, itemId => itemId == place.ItemId);
}
