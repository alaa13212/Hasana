using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class NoticeJoiner(HasanaDbContext db, IChangeActor actor, IVisibility visibility, IInboxItemReader items, IPrivateNamesReader names, INoticeWriter writer, IRichText richText) : INoticeJoiner
{
    private const int EXCERPT_LENGTH = 150;

    /// <summary>The most notices about one task that a message stands for.</summary>
    private const int MAX_ABOUT_TASK = 50;

    /// <summary>The changes that move a task's Due date.</summary>
    private static readonly ActivityKind[] DUE_DATE_MOVES =
        [ActivityKind.DueDateChanged, ActivityKind.MilestoneDateChanged, ActivityKind.DueDateExtended, ActivityKind.DueDatePutBack, ActivityKind.DueDateShifted, ActivityKind.DueDateShiftedByLink];

    public async Task<JoinedNotices> JoinAsync(WaitingNotices notices, CancellationToken cancellationToken)
    {
        (WaitingNotice picked, IReadOnlyList<WaitingNotice> waiting) = (notices.Picked, notices.Notices);
        (Dictionary<long, ToldItem> told, PrivateNames hidden) = await ReadToldAsync(notices, cancellationToken);
        List<WaitingNotice> dropped = waiting.Where(notice => !told.ContainsKey(notice.Item.Id) && (notice.IsAboutTaskOf(picked) || notice.SharesKeyWith(picked))).ToList();
        if (!told.ContainsKey(picked.Item.Id))
            return JoinedNotices.Of(new NoticeSplit([], dropped), null);

        List<WaitingNotice> sharing = waiting.Where(notice => told.GetValueOrDefault(notice.Item.Id) is { IsBehind: false }).GroupBy(notice => notice.Key)
            .Where(shared => shared.Key is not null && shared.DistinctBy(notice => notice.Item.Id).Skip(1).Any()).SelectMany(shared => shared).ToList();
        if (sharing.Contains(picked))
        {
            List<WaitingNotice> shared = sharing.Where(notice => notice.SharesKeyWith(picked)).ToList();
            List<ToldItem> counted = ToldBy(shared, told).OrderByDescending(item => item.Item.CreatedAt).ThenByDescending(item => item.ShownId).ToList();
            return JoinedNotices.Of(new NoticeSplit(shared, dropped), await CountAsync(counted, hidden, cancellationToken));
        }

        List<WaitingNotice> aboutTask = waiting.Where(notice => told.ContainsKey(notice.Item.Id) && notice.IsAboutTaskOf(picked)).Except(sharing)
            .OrderBy(notice => notice.Id != picked.Id).ThenBy(notice => notice.Id).Take(MAX_ABOUT_TASK).ToList();
        List<ToldItem> weighed = ToldBy(aboutTask, told).OrderBy(item => item.Weight).ThenByDescending(item => item.Item.CreatedAt).ThenByDescending(item => item.ShownId).ToList();
        return JoinedNotices.Of(new NoticeSplit(aboutTask, dropped), await LeadAsync(weighed, hidden, cancellationToken));
    }

    private static IEnumerable<ToldItem> ToldBy(IReadOnlyList<WaitingNotice> notices, Dictionary<long, ToldItem> told) => notices.Select(notice => notice.Item.Id).Distinct().Select(id => told[id]);

    /// <summary>What each item in the Inbox that <paramref name="waiting" /> are about still tells their recipient, by its id, and what the message may not name.</summary>
    private async Task<(Dictionary<long, ToldItem> Told, PrivateNames Hidden)> ReadToldAsync(WaitingNotices waiting, CancellationToken cancellationToken)
    {
        long[] itemIds = waiting.Notices.Select(notice => notice.Item.Id).Distinct().ToArray();
        List<InboxItem> unseen = await db.InboxItems.AsNoTracking().Include(item => item.Recipient).Include(item => item.Actor).Include(item => item.Rule!.Project).Include(item => item.Rule!.Team).Include(item => item.Team)
            .Include(item => item.Comment).Include(item => item.StatusUpdateComment).Include(item => item.Verdict).Include(item => item.DecisionRounds).ThenInclude(link => link.DecisionRound)
            .Include(item => item.ReviewRounds).ThenInclude(link => link.ReviewRound)
            .Include(item => item.WizardRound).Include(item => item.Form)
            .Where(item => (itemIds.Contains(item.Id) || itemIds.Contains(item.InFrontId!.Value)) && item.Recipient.DeactivatedAt == null
                           && db.InboxItems.Any(shown => shown.Id == (item.InFrontId ?? item.Id) && shown.SeenAt == null && shown.ArchivedAt == null && shown.SnoozedUntil == null))
            .ToListAsync(cancellationToken);
        if (unseen.Count == 0)
            return ([], PrivateNames.NONE);

        List<InboxItem> wanted = unseen.Where(item => waiting.Topics.Contains(item.Topic)).ToList();
        actor.RecordAs(waiting.Picked.Item.RecipientId);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        PrivateNames hidden = waiting.CanNamePrivateWork ? PrivateNames.NONE : await names.ReadAsync(wanted, cancellationToken);
        long[] wantedIds = wanted.Select(item => item.Id).ToArray();
        Dictionary<long, string> sentences = (await items.ReadAsync(new InboxReading(scope, hidden), items.ReadableWithBehindBy(scope).Where(item => wantedIds.Contains(item.Id)), cancellationToken))
            .Where(view => !view.Standing.IsSettled).ToDictionary(view => view.Id, view => view.Text);
        Dictionary<long, ToldItem> told = wanted.Where(item => sentences.ContainsKey(item.Id)).Select(item => new ToldItem(item, sentences[item.Id]) { IsPrivate = hidden.ItemIds.Contains(item.Id) })
            .GroupBy(item => item.ShownId, (_, change) => change.OrderBy(item => item.Weight).ThenBy(item => item.IsBehind).ThenBy(item => item.Item.Id).First())
            .ToDictionary(item => item.ShownId);
        return (told, hidden);
    }

    /// <summary>The message that counts <paramref name="told" />, each about a task of its own, in its order.</summary>
    private async Task<NoticeMessage> CountAsync(IReadOnlyList<ToldItem> told, PrivateNames hidden, CancellationToken cancellationToken)
    {
        InboxItem first = told[0].Item;
        List<InboxItem> counted = told.Select(item => item.Item).ToList();
        KnownNames known = await db.ReadKnownNamesAsync(new InboxReading(await visibility.GetScopeAsync(cancellationToken), hidden), counted, cancellationToken);
        IReadOnlyList<WrittenWords> written = first.GroupKey is null ? await ReadReasonsAsync(counted, DUE_DATE_MOVES, cancellationToken) : await ReadWordsAsync(counted, cancellationToken);
        bool hasWords = !told.Any(item => item.IsPrivate) && !written.Distinct().Skip(1).Any();
        string words = hasWords ? await ExcerptOfAsync(written[0], hidden, cancellationToken) : string.Empty;
        return NoticeMessage.Count(told, new MessageText(writer.WriteGroup(GroupWording.Of(counted, known), first.Recipient.Language), words));
    }

    /// <summary>The message in which the first of <paramref name="told" />, all about one task, speaks for the others.</summary>
    private async Task<NoticeMessage> LeadAsync(IReadOnlyList<ToldItem> told, PrivateNames hidden, CancellationToken cancellationToken)
    {
        InboxItem first = told[0].Item;
        string words = told[0].IsPrivate ? string.Empty : await ExcerptOfAsync((await ReadWordsAsync([first], cancellationToken))[0], hidden, cancellationToken);
        return NoticeMessage.Lead(told, new MessageText(told[0].Sentence, words)
        {
            More = told.Count == 1 ? null : writer.WriteMore(told.Count - 1, first.Recipient.Language),
        });
    }

    /// <summary>The comment, the verdict's note, the question, the Wizard round's title or the reason for declining or returning, after what tells the deliverable declined from others if anything, behind each of <paramref name="told" />, in its order.</summary>
    private async Task<IReadOnlyList<WrittenWords>> ReadWordsAsync(IReadOnlyList<InboxItem> told, CancellationToken cancellationToken)
    {
        if (!told.All(item => item.Kind.HasReason()))
            return told.Select(WordsOf).ToList();

        IReadOnlyDictionary<long, DeliverableHeading> headings = await db.ReadHeadingsAsync(told.Select(DeliverableIdOf).OfType<long>().Distinct().ToList(), cancellationToken);
        return (await ReadReasonsAsync(told, GivenReasonExtensions.REASONED, cancellationToken))
            .Zip(told, (reason, item) => DeliverableIdOf(item) is { } id && headings.TryGetValue(id, out DeliverableHeading heading) && heading.IsTelling
                ? reason with { Text = $"{writer.WriteHeading(heading, item.Recipient.Language).Isolated()}: {reason.Text}" }
                : reason)
            .ToList();
    }

    /// <summary>The reason given with the latest change of <paramref name="kinds" /> that the task of each of <paramref name="told" /> had when it was told, in its order.</summary>
    private async Task<IReadOnlyList<WrittenWords>> ReadReasonsAsync(IReadOnlyList<InboxItem> told, ActivityKind[] kinds, CancellationToken cancellationToken)
    {
        long[] itemIds = told.Where(item => item.Kind != NoticeKind.DueDateChangeUndone).Select(item => item.Id).ToArray();
        IReadOnlyDictionary<long, string?> reasons = await db.ReadReasonsAsync(itemIds, kinds, cancellationToken);
        return told.Select(item => new WrittenWords(reasons.GetValueOrDefault(item.Id) ?? string.Empty, IsRich: false)).ToList();
    }

    /// <summary>The id of the deliverable <paramref name="item" /> is about; null for none.</summary>
    private static long? DeliverableIdOf(InboxItem item) => item.ReviewRounds.FirstOrDefault()?.ReviewRound.DeliverableId;

    /// <summary>The words <paramref name="item" /> itself leads to, empty for none.</summary>
    private static WrittenWords WordsOf(InboxItem item)
    {
        if ((item.Said ?? MentioningWordsOf(item)) is { } body)
            return new WrittenWords(body, IsRich: true);

        string? question = NoticeFacts.Of(item.Kind).Subject switch
        {
            InboxSubject.Decision => item.DecisionRounds.FirstOrDefault()?.DecisionRound.Question,
            InboxSubject.WizardRound => item.WizardRound?.Title,
            _ => null,
        };
        return new WrittenWords(question ?? string.Empty, IsRich: false);
    }

    /// <summary>The text of a Decision request that mentions the recipient of <paramref name="item" />; null when none does.</summary>
    private static string? MentioningWordsOf(InboxItem item)
    {
        if (item.MentionPlace != MentionPlace.Decision)
            return null;

        DecisionRound round = item.DecisionRounds[0].DecisionRound;
        return item.IsMentionedInAnswer ? round.Answer : round.Context;
    }

    /// <summary>The start of <paramref name="words" />, in which work that not everyone may read shows as private unless <paramref name="hidden" /> is nothing.</summary>
    private async Task<string> ExcerptOfAsync(WrittenWords words, PrivateNames hidden, CancellationToken cancellationToken)
    {
        if (!words.IsRich)
            return words.Text.Trim().CutTo(EXCERPT_LENGTH);

        return hidden.IsEveryNameShown
            ? (await richText.ExcerptAsync([words.Text], EXCERPT_LENGTH, cancellationToken))[0]
            : await richText.ExcerptForAnybodyAsync(words.Text, EXCERPT_LENGTH, cancellationToken);
    }

    /// <summary>What a person wrote, as rich text or plain.</summary>
    private readonly record struct WrittenWords(string Text, bool IsRich);
}
