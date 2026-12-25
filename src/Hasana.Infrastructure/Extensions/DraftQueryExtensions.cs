using System.Text.Json;
using Hasana.Application.Forms;
using Hasana.Domain.Drafts;
using Hasana.Infrastructure.Drafts;
using Hasana.RemoteService;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds drafts, and reads what they hold.</summary>
internal static class DraftQueryExtensions
{
    /// <summary>The one draft of <paramref name="authorId" /> in <paramref name="place" />.</summary>
    public static IQueryable<Draft> Of(this IQueryable<Draft> drafts, long authorId, DraftPlace place) =>
        drafts.Where(draft => draft.AuthorId == authorId).WherePart(DraftKindFacts.Of(place.Kind).ItemId, itemId => itemId == place.ItemId);

    /// <summary>The answers to a form that <paramref name="draft" /> holds; none for a comment.</summary>
    public static IReadOnlyList<SubmittedAnswer> ReadAnswers(this Draft draft) => draft.Answers is { } answers ? JsonSerializer.Deserialize<List<SubmittedAnswer>>(answers, RemoteJson.OPTIONS)! : [];
}
