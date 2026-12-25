using Hasana.Application.Inbox;
using Hasana.Application.Push;
using Hasana.Application.Visibility;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.People;
using Hasana.Domain.Push;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Push;

internal sealed class PushMessages(HasanaDbContext db, IChangeActor actor, IVisibility visibility, IInboxItemReader items, INoticeWriter writer, IRichText richText) : IPushMessages
{
    private const int EXCERPT_LENGTH = 150;

    /// <summary>The most characters of a title.</summary>
    private const int MAX_TITLE_LENGTH = 500;

    public async Task<PushMessage?> TryComposeAsync(IReadOnlyList<long> itemIds, CancellationToken cancellationToken)
    {
        List<InboxItem> unseen = await db.InboxItems.AsNoTracking().Include(item => item.Recipient).Include(item => item.Comment).Include(item => item.StatusUpdateComment)
            .Include(item => item.Verdict).Include(item => item.DecisionRounds).ThenInclude(link => link.DecisionRound).Include(item => item.WizardRound)
            .Where(item => (itemIds.Contains(item.Id) || itemIds.Contains(item.InFrontId!.Value)) && item.Recipient.DeactivatedAt == null
                           && db.InboxItems.Any(shown => shown.Id == (item.InFrontId ?? item.Id) && shown.SeenAt == null && shown.ArchivedAt == null && shown.SnoozedUntil == null))
            .ToListAsync(cancellationToken);
        if (unseen.Count == 0)
            return null;

        Person recipient = unseen[0].Recipient;
        List<PushChoice> chosen = await db.PushChoices.AsNoTracking().Where(choice => choice.PersonId == recipient.Id).ToListAsync(cancellationToken);
        HashSet<NoticeTopic> sent = PushChoiceView.ListOf(chosen).Where(choice => choice.IsOn).Select(choice => choice.Topic).ToHashSet();
        List<InboxItem> wanted = unseen.Where(item => sent.Contains(item.Topic)).ToList();
        Dictionary<long, InboxItemView> waiting = await ReadWaitingAsync(recipient.Id, wanted, cancellationToken);
        List<InboxItem> told = wanted.Where(item => waiting.ContainsKey(item.Id))
            .GroupBy(ShownIdOf, (_, change) => change.OrderBy(WeightOf).ThenBy(item => item.InFrontId is not null).ThenBy(item => item.Id).First())
            .OrderBy(WeightOf).ThenByDescending(item => item.CreatedAt).ThenByDescending(ShownIdOf).ToList();
        if (told is not [{ } first, .. { } others])
            return null;

        Language language = recipient.Language;
        string[] body = [others.Count == 0 ? string.Empty : writer.WriteMore(others.Count, language), await ExcerptOfAsync(first, cancellationToken)];
        return new PushMessage(waiting[first.Id].Text.CutTo(MAX_TITLE_LENGTH), string.Join('\n', body.Where(line => line.Length > 0)), InboxLink.PathOfMessage(told.Select(ShownIdOf).ToList()),
            language.Code, language.HtmlDirection, $"inbox-{ShownIdOf(first).ToInvariantString()}");
    }

    /// <summary>The id of the item in the Inbox that <paramref name="item" /> is or is kept behind.</summary>
    private static long ShownIdOf(InboxItem item) => item.InFrontId ?? item.Id;

    private static NoticeWeight WeightOf(InboxItem item) => NoticeFacts.WeightOf(item.Kind, item.Queue);

    /// <summary>Those of <paramref name="wanted" /> their recipient may still read and whose request still waits, by id.</summary>
    private async Task<Dictionary<long, InboxItemView>> ReadWaitingAsync(long recipientId, IReadOnlyList<InboxItem> wanted, CancellationToken cancellationToken)
    {
        actor.RecordAs(recipientId);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        long[] ids = wanted.Select(item => item.Id).ToArray();
        return (await items.ReadAsync(scope, items.ReadableWithBehindBy(scope).Where(item => ids.Contains(item.Id)), cancellationToken))
            .Where(view => !view.Standing.IsSettled).ToDictionary(view => view.Id);
    }

    /// <summary>The start of the comment, the verdict's note, the question or the Wizard round's title behind <paramref name="item" />; empty for none.</summary>
    private async Task<string> ExcerptOfAsync(InboxItem item, CancellationToken cancellationToken)
    {
        if ((item.Comment?.Body ?? item.StatusUpdateComment?.Body) is { } body)
            return (await richText.ExcerptAsync([body], EXCERPT_LENGTH, cancellationToken))[0];

        string? question = NoticeFacts.Of(item.Kind).Subject switch
        {
            InboxSubject.Decision => item.DecisionRounds.FirstOrDefault()?.DecisionRound.Question,
            InboxSubject.WizardRound => item.WizardRound?.Title,
            _ => null,
        };
        return (item.Verdict?.Comment ?? question ?? string.Empty).Trim().CutTo(EXCERPT_LENGTH);
    }
}
