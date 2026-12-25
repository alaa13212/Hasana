using Hasana.Domain.Drafts;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for queries over drafts.</summary>
internal static class DraftQueryExtensions
{
    /// <summary>The one draft of <paramref name="authorId" /> in <paramref name="place" />.</summary>
    public static IQueryable<Draft> Of(this IQueryable<Draft> drafts, long authorId, DraftPlace place)
    {
        IQueryable<Draft> own = drafts.Where(draft => draft.AuthorId == authorId);
        return place.Kind switch
        {
            DraftKind.Comment => own.Where(draft => draft.TaskId == place.ItemId),
            DraftKind.StatusUpdate => own.Where(draft => draft.ProjectId == place.ItemId),
            DraftKind.GoalStatusUpdate => own.Where(draft => draft.GoalId == place.ItemId),
            DraftKind.StatusUpdateComment => own.Where(draft => draft.StatusUpdateId == place.ItemId),
            DraftKind.Verdict => own.Where(draft => draft.DeliverableId == place.ItemId),
            _ => throw new ArgumentOutOfRangeException(nameof(place), place.Kind, "No draft is kept there."),
        };
    }
}
