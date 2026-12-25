using Hasana.Application.Jobs;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Mentions;

internal sealed class DescriptionMentions(
    HasanaDbContext db,
    IWorkChanges changes,
    IMentionFollowing following,
    IMentionRelating relating,
    INoticeProducer notices,
    IChangeActor actor,
    IJobQueue jobs,
    TimeProvider clock) : IDescriptionMentions
{
    private static readonly TimeSpan END_AFTER = TimeSpan.FromMinutes(5);

    public async Task HoldAsync(DescriptionWriting writing, CancellationToken cancellationToken)
    {
        List<MentionLink> before = SettledIn(writing.Item, writing.Before, cancellationToken);
        List<MentionLink> after = SettledIn(writing.Item, writing.After, cancellationToken);
        if (actor.PersonId is not { } writerId)
        {
            await TellAsync(writing.Item, after.Except(before).ToHashSet(), cancellationToken);
            return;
        }

        Dictionary<MentionLink, PendingMention> held = await HeldOn(writing.Item).ToDictionaryAsync(mention => new MentionLink(mention.Kind, mention.TargetId), cancellationToken);
        bool isWriting = held.Values.Any(mention => mention.WriterId == writerId);
        foreach (MentionLink added in after.Except(before))
        {
            if (!held.TryGetValue(added, out PendingMention? mention))
            {
                held[added] = Hold(writing.Item, added);
                held[added].IsNew = true;
            }
            else if (mention.IsNew)
                mention.WriterId = writerId;
        }

        foreach (MentionLink removed in before.Except(after).Where(link => !held.ContainsKey(link)))
            held[removed] = Hold(writing.Item, removed);

        DateTimeOffset now = clock.GetUtcNow();
        List<PendingMention> own = held.Values.Where(mention => mention.WriterId == writerId).ToList();
        own.ForEach(mention => mention.WrittenAt = now);
        if (own.Count > 0 && !isWriting)
            await jobs.EnqueueAtAsync(new WritingEnd(writing.Item, writerId), now + END_AFTER, cancellationToken);

        if (actor.IsAgent)
            await SettleEachAsync(writing.Item, after.Except(before).Select(added => held[added]).Where(mention => mention.IsNew).ToList(), cancellationToken);
    }

    public async Task SettleAsync(DescribedItem item, CancellationToken cancellationToken)
    {
        if (actor.PersonId is null)
            return;

        List<PendingMention> added = await OwnOn(item).AsNoTracking().Where(mention => mention.IsNew).ToListAsync(cancellationToken);
        if (added.Count > 0)
        {
            Settling settling = Settling.Of(item, added);
            await ChangeAsync(settling, () => SettleHeldAsync(settling, cancellationToken), cancellationToken);
        }
    }

    public async Task EndAsync(DescribedItem item, CancellationToken cancellationToken)
    {
        List<PendingMention> own = await OwnOn(item).AsNoTracking().ToListAsync(cancellationToken);
        if (own.Count == 0)
            return;

        Settling settling = Settling.Of(item, own);
        await ChangeAsync(settling, async () =>
        {
            DateTimeOffset? endsAt = await OwnOn(item).MaxAsync(mention => (DateTimeOffset?)mention.WrittenAt, cancellationToken) + END_AFTER;
            if (endsAt is null)
                return;

            if (endsAt > clock.GetUtcNow())
            {
                await jobs.EnqueueAtAsync(new WritingEnd(item, actor.RequirePersonId()), endsAt.Value, cancellationToken);
                return;
            }

            await SettleHeldAsync(settling, cancellationToken);
            db.PendingMentions.RemoveRange(await OwnOn(item).ToListAsync(cancellationToken));
        }, cancellationToken);
    }

    /// <summary>The Mentions in <paramref name="description" /> that something is done about on an item of its kind.</summary>
    private static List<MentionLink> SettledIn(DescribedItem item, string description, CancellationToken cancellationToken) => description.Mentions(cancellationToken)
        .Where(mention => mention.Kind is MentionKind.Person or MentionKind.Team || (mention.Kind == MentionKind.Task && item.Kind == DescribedKind.Task)).ToList();

    private IQueryable<PendingMention> HeldOn(DescribedItem item) => db.PendingMentions.Where(mention => mention.ItemKind == item.Kind && mention.ItemId == item.Id);

    /// <summary>The Mentions the caller holds on <paramref name="item" />.</summary>
    private IQueryable<PendingMention> OwnOn(DescribedItem item)
    {
        long writerId = actor.RequirePersonId();
        return HeldOn(item).Where(mention => mention.WriterId == writerId);
    }

    private PendingMention Hold(DescribedItem item, MentionLink link)
    {
        PendingMention mention = new() { ItemKind = item.Kind, ItemId = item.Id, Kind = link.Kind, TargetId = link.Id, WriterId = actor.RequirePersonId() };
        db.PendingMentions.Add(mention);
        return mention;
    }

    /// <summary>Runs <paramref name="settle" /> while holding the item and the tasks of <paramref name="settling" />, and saves.</summary>
    private Task ChangeAsync(Settling settling, Func<Task> settle, CancellationToken cancellationToken) => settling.Item.Kind switch
    {
        DescribedKind.Task => changes.ChangeTasksAsync([settling.Item.Id, .. settling.LinkedTasks], settle, cancellationToken),
        DescribedKind.Project => changes.ChangeOnProjectAsync(settling.Item.Id, settle, cancellationToken),
        _ => db.ChangeHoldingGoalAsync(settling.Item.Id, async () =>
        {
            await settle();
            await changes.SaveSoFarAsync(cancellationToken);
        }),
    };

    /// <summary>Settles the caller's new Mentions on the item, leaving those of tasks that <paramref name="settling" /> does not hold.</summary>
    private async Task SettleHeldAsync(Settling settling, CancellationToken cancellationToken)
    {
        (DescribedItem item, long[] linkedTasks) = settling;
        await SettleEachAsync(item, await OwnOn(item).Where(mention => mention.IsNew && (mention.Kind != MentionKind.Task || linkedTasks.Contains(mention.TargetId))).ToListAsync(cancellationToken), cancellationToken);
    }

    /// <summary>Settles <paramref name="added" />, new Mentions of the item, within the open change.</summary>
    private async Task SettleEachAsync(DescribedItem item, List<PendingMention> added, CancellationToken cancellationToken)
    {
        if (added.Count == 0)
            return;

        List<MentionLink> standing = await TellAsync(item, added.Select(mention => mention.Link).ToHashSet(), cancellationToken);
        foreach (PendingMention mention in added)
        {
            if (standing.Contains(mention.Link))
                mention.IsNew = false;
            else
                db.PendingMentions.Remove(mention);
        }
    }

    /// <summary>Does what those of <paramref name="added" /> ask that the description of <paramref name="item" /> still has, and answers them; none for an item that is gone.</summary>
    private async Task<List<MentionLink>> TellAsync(DescribedItem item, HashSet<MentionLink> added, CancellationToken cancellationToken)
    {
        switch (item.Kind)
        {
            case DescribedKind.Task when await db.Tasks.SingleOrDefaultAsync(task => task.Id == item.Id, cancellationToken) is { } task:
                {
                    List<MentionLink> standing = StandingIn(task.Description);
                    MentioningTask mentioning = new(task.Id, standing);
                    await following.FollowMentionedPeopleAsync([mentioning], cancellationToken);
                    await notices.ProduceDescriptionMentionsAsync(task, standing, cancellationToken);
                    await relating.RelateMentionedTasksAsync([mentioning], cancellationToken);
                    return standing;
                }
            case DescribedKind.Project when await db.Projects.SingleOrDefaultAsync(project => project.Id == item.Id, cancellationToken) is { } project:
                {
                    List<MentionLink> standing = StandingIn(project.Description);
                    await notices.ProduceProjectDescriptionMentionsAsync(project, standing, cancellationToken);
                    return standing;
                }
            case DescribedKind.Goal when await db.Goals.SingleOrDefaultAsync(goal => goal.Id == item.Id, cancellationToken) is { } goal:
                {
                    List<MentionLink> standing = StandingIn(goal.Description);
                    await notices.ProduceGoalDescriptionMentionsAsync(goal, standing, cancellationToken);
                    return standing;
                }
            default:
                return [];
        }

        List<MentionLink> StandingIn(string description) => description.Mentions(cancellationToken).Where(added.Contains).ToList();
    }

    /// <summary>An item whose Mentions are settled, and the ids of the tasks among them.</summary>
    private readonly record struct Settling(DescribedItem Item, long[] LinkedTasks)
    {
        public static Settling Of(DescribedItem item, IEnumerable<PendingMention> mentions) => new(item, mentions.Select(mention => mention.Link).IdsOf(MentionKind.Task));
    }
}
