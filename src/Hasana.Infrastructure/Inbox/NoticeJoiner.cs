using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class NoticeJoiner(HasanaDbContext db, IChangeActor actor, IVisibility visibility, IInboxItemReader items, INoticeWriter writer, IRichText richText) : INoticeJoiner
{
    private const int EXCERPT_LENGTH = 150;

    /// <summary>The most notices about one task that a message stands for.</summary>
    private const int MAX_ABOUT_TASK = 50;

    public async Task<JoinedNotices> JoinAsync(WaitingNotices notices, CancellationToken cancellationToken)
    {
        (WaitingNotice picked, IReadOnlyList<WaitingNotice> waiting) = (notices.Picked, notices.Notices);
        Dictionary<long, ToldItem> told = await ReadToldAsync(notices, cancellationToken);
        long[] dropped = waiting.Where(notice => !told.ContainsKey(notice.Item.Id) && (notice.IsAboutTaskOf(picked) || notice.SharesKeyWith(picked))).Select(notice => notice.Id).ToArray();
        if (!told.ContainsKey(picked.Item.Id))
            return new JoinedNotices([], dropped, null);

        List<WaitingNotice> sharing = waiting.Where(notice => told.GetValueOrDefault(notice.Item.Id) is { IsBehind: false }).GroupBy(notice => notice.Key)
            .Where(shared => shared.Key is not null && shared.DistinctBy(notice => notice.Item.Id).Skip(1).Any()).SelectMany(shared => shared).ToList();
        if (sharing.Contains(picked))
        {
            List<WaitingNotice> shared = sharing.Where(notice => notice.SharesKeyWith(picked)).ToList();
            List<ToldItem> counted = ToldBy(shared, told).OrderByDescending(item => item.Item.CreatedAt).ThenByDescending(item => item.ShownId).ToList();
            return new JoinedNotices(IdsOf(shared), dropped, await CountAsync(counted, cancellationToken)) { WaitsUntil = NoticeWait.EndOf(shared.Select(notice => notice.QueuedAt).ToList()) };
        }

        List<WaitingNotice> aboutTask = waiting.Where(notice => told.ContainsKey(notice.Item.Id) && notice.IsAboutTaskOf(picked)).Except(sharing)
            .OrderBy(notice => notice.Id != picked.Id).ThenBy(notice => notice.Id).Take(MAX_ABOUT_TASK).ToList();
        List<ToldItem> weighed = ToldBy(aboutTask, told).OrderBy(item => item.Weight).ThenByDescending(item => item.Item.CreatedAt).ThenByDescending(item => item.ShownId).ToList();
        return new JoinedNotices(IdsOf(aboutTask), dropped, await LeadAsync(weighed, cancellationToken));
    }

    private static long[] IdsOf(IReadOnlyList<WaitingNotice> notices) => notices.Select(notice => notice.Id).ToArray();

    private static IEnumerable<ToldItem> ToldBy(IReadOnlyList<WaitingNotice> notices, Dictionary<long, ToldItem> told) => notices.Select(notice => notice.Item.Id).Distinct().Select(id => told[id]);

    /// <summary>What each item in the Inbox that <paramref name="waiting" /> are about still tells their recipient, by its id.</summary>
    private async Task<Dictionary<long, ToldItem>> ReadToldAsync(WaitingNotices waiting, CancellationToken cancellationToken)
    {
        long[] itemIds = waiting.Notices.Select(notice => notice.Item.Id).Distinct().ToArray();
        List<InboxItem> unseen = await db.InboxItems.AsNoTracking().Include(item => item.Recipient).Include(item => item.Actor).Include(item => item.Rule!.Project).Include(item => item.Team)
            .Include(item => item.Comment).Include(item => item.StatusUpdateComment).Include(item => item.Verdict).Include(item => item.DecisionRounds).ThenInclude(link => link.DecisionRound)
            .Include(item => item.WizardRound)
            .Where(item => (itemIds.Contains(item.Id) || itemIds.Contains(item.InFrontId!.Value)) && item.Recipient.DeactivatedAt == null
                           && db.InboxItems.Any(shown => shown.Id == (item.InFrontId ?? item.Id) && shown.SeenAt == null && shown.ArchivedAt == null && shown.SnoozedUntil == null))
            .ToListAsync(cancellationToken);
        if (unseen.Count == 0)
            return [];

        List<InboxItem> wanted = unseen.Where(item => waiting.Topics.Contains(item.Topic)).ToList();
        actor.RecordAs(waiting.Picked.Item.RecipientId);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        long[] wantedIds = wanted.Select(item => item.Id).ToArray();
        Dictionary<long, string> sentences = (await items.ReadAsync(scope, items.ReadableWithBehindBy(scope).Where(item => wantedIds.Contains(item.Id)), cancellationToken))
            .Where(view => !view.Standing.IsSettled).ToDictionary(view => view.Id, view => view.Text);
        return wanted.Where(item => sentences.ContainsKey(item.Id)).Select(item => new ToldItem(item, sentences[item.Id]))
            .GroupBy(item => item.ShownId, (_, change) => change.OrderBy(item => item.Weight).ThenBy(item => item.IsBehind).ThenBy(item => item.Item.Id).First())
            .ToDictionary(item => item.ShownId);
    }

    /// <summary>The message that counts <paramref name="told" />, each about a task of its own, in its order.</summary>
    private async Task<NoticeMessage> CountAsync(IReadOnlyList<ToldItem> told, CancellationToken cancellationToken)
    {
        InboxItem first = told[0].Item;
        List<InboxItem> counted = told.Select(item => item.Item).ToList();
        IReadOnlySet<long> knownRules = await db.ReadKnownRulesAsync(await visibility.GetScopeAsync(cancellationToken), counted.Select(item => item.RuleId), cancellationToken);
        IReadOnlyList<WrittenWords> written = await ReadWordsAsync(counted, cancellationToken);
        return new NoticeMessage(first.Recipient.Language, writer.WriteGroup(GroupWording.Of(counted, knownRules), first.Recipient.Language),
            written.Distinct().Skip(1).Any() ? string.Empty : await ExcerptOfAsync(written[0], cancellationToken), told.Select(item => item.ShownId).ToList())
        {
            IsCount = true,
            IsInboxGroup = first.GroupKey is not null,
        };
    }

    /// <summary>The message in which the first of <paramref name="told" />, all about one task, speaks for the others.</summary>
    private async Task<NoticeMessage> LeadAsync(IReadOnlyList<ToldItem> told, CancellationToken cancellationToken)
    {
        InboxItem first = told[0].Item;
        IReadOnlyList<WrittenWords> written = await ReadWordsAsync([first], cancellationToken);
        return new NoticeMessage(first.Recipient.Language, told[0].Sentence, await ExcerptOfAsync(written[0], cancellationToken), told.Select(item => item.ShownId).ToList())
        {
            More = told.Count == 1 ? string.Empty : writer.WriteMore(told.Count - 1, first.Recipient.Language),
        };
    }

    /// <summary>The comment, the verdict's note, the question, the Wizard round's title or the reason for declining behind each of <paramref name="told" />, in its order.</summary>
    private async Task<IReadOnlyList<WrittenWords>> ReadWordsAsync(IReadOnlyList<InboxItem> told, CancellationToken cancellationToken)
    {
        long[] declinedIds = told.Where(item => item.Kind == NoticeKind.Declined).Select(item => item.TaskId).OfType<long>().ToArray();
        Dictionary<long, string?> reasons = declinedIds.Length == 0
            ? []
            : (await db.TaskActivities.Where(entry => declinedIds.Contains(entry.TaskId) && entry.Kind == ActivityKind.Declined).Select(entry => new { entry.TaskId, entry.Id, entry.To })
                .ToListAsync(cancellationToken)).GroupBy(entry => entry.TaskId).ToDictionary(entries => entries.Key, entries => entries.MaxBy(entry => entry.Id)!.To);
        return told.Select(item => WordsOf(item) ?? new WrittenWords((item.TaskId is { } taskId ? reasons.GetValueOrDefault(taskId) : null) ?? string.Empty, IsRich: false)).ToList();
    }

    /// <summary>The words <paramref name="item" /> itself leads to; null for none.</summary>
    private static WrittenWords? WordsOf(InboxItem item)
    {
        if ((item.Comment?.Body ?? item.StatusUpdateComment?.Body) is { } body)
            return new WrittenWords(body, IsRich: true);

        string? question = NoticeFacts.Of(item.Kind).Subject switch
        {
            InboxSubject.Decision => item.DecisionRounds.FirstOrDefault()?.DecisionRound.Question,
            InboxSubject.WizardRound => item.WizardRound?.Title,
            _ => null,
        };
        return (item.Verdict?.Comment ?? question) is { } plain ? new WrittenWords(plain, IsRich: false) : null;
    }

    /// <summary>The start of <paramref name="words" />.</summary>
    private async Task<string> ExcerptOfAsync(WrittenWords words, CancellationToken cancellationToken) =>
        words.IsRich ? (await richText.ExcerptAsync([words.Text], EXCERPT_LENGTH, cancellationToken))[0] : words.Text.Trim().CutTo(EXCERPT_LENGTH);

    /// <summary>What an item in the Inbox is told as: itself or one kept behind it, and its sentence.</summary>
    private sealed record ToldItem(InboxItem Item, string Sentence)
    {
        /// <summary>The id of the item in the Inbox.</summary>
        public long ShownId => Item.InFrontId ?? Item.Id;

        public bool IsBehind => Item.InFrontId is not null;

        public NoticeWeight Weight => NoticeFacts.WeightOf(Item.Kind, Item.Queue);
    }

    /// <summary>What a person wrote, as rich text or plain.</summary>
    private readonly record struct WrittenWords(string Text, bool IsRich);
}
