using Hasana.Application.Inbox;
using Hasana.Application.Visibility;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Push;

internal sealed class PushMessages(HasanaDbContext db, IChangeActor actor, IVisibility visibility, IInboxItemReader items, IRichText richText) : IPushMessages
{
    private const int EXCERPT_LENGTH = 150;

    /// <summary>The most characters of a title, which keep a message within what push services take.</summary>
    private const int MAX_TITLE_LENGTH = 500;

    public async Task<PushMessage?> TryComposeAsync(long itemId, CancellationToken cancellationToken)
    {
        InboxItem? item = await db.InboxItems.AsNoTracking().Include(candidate => candidate.Recipient).Include(candidate => candidate.Comment).Include(candidate => candidate.StatusUpdateComment)
            .Include(candidate => candidate.Verdict).Include(candidate => candidate.DecisionRounds).ThenInclude(link => link.DecisionRound)
            .SingleOrDefaultAsync(candidate => candidate.Id == itemId && candidate.SeenAt == null && candidate.ArchivedAt == null && candidate.SnoozedUntil == null
                                               && candidate.Recipient.DeactivatedAt == null, cancellationToken);
        if (item is null)
            return null;

        actor.RecordAs(item.RecipientId);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        InboxItemView? view = (await items.ReadAsync(scope, items.ReadableBy(scope).Where(candidate => candidate.Id == itemId), cancellationToken)).SingleOrDefault();
        if (view is null)
            return null;

        Language language = item.Recipient.Language;
        return new PushMessage(view.Text.CutTo(MAX_TITLE_LENGTH), await ExcerptOfAsync(item, cancellationToken), InboxLink.PathOf(itemId), language.Code, language.HtmlDirection, $"inbox-{itemId.ToInvariantString()}");
    }

    /// <summary>The start of the comment, the verdict's note or the question behind <paramref name="item" />; empty for none.</summary>
    private async Task<string> ExcerptOfAsync(InboxItem item, CancellationToken cancellationToken)
    {
        if ((item.Comment?.Body ?? item.StatusUpdateComment?.Body) is { } body)
            return (await richText.ExcerptAsync([body], EXCERPT_LENGTH, cancellationToken))[0];

        string? question = NoticeFacts.Of(item.Kind).Subject == InboxSubject.Decision ? item.DecisionRounds.FirstOrDefault()?.DecisionRound.Question : null;
        return (item.Verdict?.Comment ?? question ?? string.Empty).Trim().CutTo(EXCERPT_LENGTH);
    }
}
