using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class InboxStandingReader(HasanaDbContext db) : IInboxStandingReader
{
    private static readonly InboxItemStanding SETTLED = new(IsSettled: true);

    public async Task<IReadOnlyDictionary<long, AskedStanding>> ReadAsync(long personId, IReadOnlyList<InboxItem> items, CancellationToken cancellationToken)
    {
        List<ItemConcern> concerns = items.Select(item => new ItemConcern(item, InboxItemConcern.Of(item.Kind))).ToList();
        List<LinkedRound> rounds =
        [
            .. await ReadReviewRoundsAsync(personId, ItemIdsAbout(concerns, InboxSubject.Review), cancellationToken),
            .. await ReadDecisionRoundsAsync(personId, ItemIdsAbout(concerns, InboxSubject.Decision), cancellationToken),
        ];
        StandingContext context = new(
            personId,
            rounds.ToLookup(round => round.InboxItemId),
            await ReadPausedAsync(concerns.Where(entry => entry.Concern.Subject == InboxSubject.Assignment).Select(entry => entry.Item.TaskId).OfType<long>().Distinct().ToArray(), cancellationToken),
            concerns.Any(entry => entry.Concern.Answerer == InboxAnswerer.Team) ? await ReadDispatchedTeamsAsync(personId, cancellationToken) : []);
        return concerns.ToDictionary(entry => entry.Item.Id, entry => StandingOf(entry, context));
    }

    private static long[] ItemIdsAbout(List<ItemConcern> concerns, InboxSubject subject) =>
        concerns.Where(entry => entry.Concern.Subject == subject).Select(entry => entry.Item.Id).ToArray();

    private static AskedStanding StandingOf(ItemConcern entry, StandingContext context) => entry.Concern.Subject switch
    {
        InboxSubject.Review or InboxSubject.Decision => StandingOfRounds(entry, context),
        InboxSubject.Assignment => new AskedStanding(null, StandingOfAssignment(entry.Item.Task, context)),
        InboxSubject.Intake => new AskedStanding(null, StandingInIntake(entry.Item.Task, context)),
        _ => default,
    };

    /// <summary>The round still waiting that is due first and how many more wait, else the first round.</summary>
    private static AskedStanding StandingOfRounds(ItemConcern entry, StandingContext context)
    {
        InboxAnswerer answerer = entry.Concern.Answerer;
        List<LinkedRound> rounds = context.Rounds[entry.Item.Id].OrderBy(round => round.DueDate).ThenBy(round => round.RoundId).ToList();
        List<LinkedRound> waiting = rounds.Where(round => context.IsWaiting(round, answerer)).ToList();
        int moreCount = Math.Max(waiting.Count - 1, 0);
        string? asked = (waiting.FirstOrDefault() ?? rounds.FirstOrDefault())?.Label.NullIfBlank();
        if (answerer is not (InboxAnswerer.Reader or InboxAnswerer.Team))
            return new AskedStanding(asked, new InboxItemStanding(MoreCount: moreCount));

        return new AskedStanding(asked, waiting.Count == 0 ? SETTLED : new InboxItemStanding(waiting[0].DueDate, MoreCount: moreCount));
    }

    private static InboxItemStanding StandingOfAssignment(TaskItem? task, StandingContext context)
    {
        if (task is null || task.IsClosed || task.AssigneeId != context.PersonId)
            return SETTLED;

        return new InboxItemStanding(context.PausedTasks.Contains(task.Id) ? null : task.DueDate);
    }

    private static InboxItemStanding StandingInIntake(TaskItem? task, StandingContext context) =>
        task is { IsInIntake: true, AssigneeTeamId: { } teamId } && context.DispatchedTeams.Contains(teamId)
            ? new InboxItemStanding(task.RequestedDate, IsRequestedDate: true)
            : SETTLED;

    private async Task<List<LinkedRound>> ReadReviewRoundsAsync(long personId, long[] itemIds, CancellationToken cancellationToken)
    {
        if (itemIds.Length == 0)
            return [];

        IQueryable<ReviewRound> waiting = db.WaitingReviewRounds();
        IQueryable<ReviewRound> wanted = waiting.Where(WaitingRoundExtensions.VerdictWantedFrom(personId));
        return await db.InboxItemReviewRounds.AsNoTracking()
            .Where(link => itemIds.Contains(link.InboxItemId))
            .Select(link => new LinkedRound(
                link.InboxItemId,
                link.ReviewRoundId,
                link.ReviewRound.Deliverable.Name,
                link.ReviewRound.DueDate,
                link.ReviewRound.Deliverable.TeamId,
                waiting.Any(round => round.Id == link.ReviewRoundId),
                wanted.Any(round => round.Id == link.ReviewRoundId)))
            .ToListAsync(cancellationToken);
    }

    private async Task<List<LinkedRound>> ReadDecisionRoundsAsync(long personId, long[] itemIds, CancellationToken cancellationToken)
    {
        if (itemIds.Length == 0)
            return [];

        IQueryable<DecisionRound> waiting = db.WaitingDecisionRounds();
        IQueryable<DecisionRound> wanted = waiting.Where(WaitingRoundExtensions.DecisionWantedFrom(personId));
        return await db.InboxItemDecisionRounds.AsNoTracking()
            .Where(link => itemIds.Contains(link.InboxItemId))
            .Select(link => new LinkedRound(
                link.InboxItemId,
                link.DecisionRoundId,
                link.DecisionRound.Question,
                link.DecisionRound.AnswerBy,
                link.DecisionRound.TeamId,
                waiting.Any(round => round.Id == link.DecisionRoundId),
                wanted.Any(round => round.Id == link.DecisionRoundId)))
            .ToListAsync(cancellationToken);
    }

    private async Task<HashSet<long>> ReadPausedAsync(long[] taskIds, CancellationToken cancellationToken) =>
        taskIds.Length == 0 ? [] : await db.OpenDueDatePauses.Where(pause => taskIds.Contains(pause.TaskId)).Select(pause => pause.TaskId).ToHashSetAsync(cancellationToken);

    /// <summary>The ids of the teams whose Intake the person triages and whose requests they route.</summary>
    private async Task<HashSet<long>> ReadDispatchedTeamsAsync(long personId, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        WorkspaceStanding standing = await db.ReadStandingAsync(personId, cancellationToken);
        return tree.TeamIds.Where(teamId => tree.RightsIn(teamId, standing).Has(TeamRight.Dispatch)).ToHashSet();
    }

    private readonly record struct ItemConcern(InboxItem Item, InboxItemConcern Concern);

    /// <summary>A Review or Decision round an item is about: whether it waits for an answer, and whether for the reader's own.</summary>
    private sealed record LinkedRound(long InboxItemId, long RoundId, string Label, DateOnly DueDate, long? TeamId, bool IsWaiting, bool IsWantedFromReader);

    private sealed record StandingContext(long PersonId, ILookup<long, LinkedRound> Rounds, HashSet<long> PausedTasks, HashSet<long> DispatchedTeams)
    {
        /// <summary>Whether <paramref name="round" /> still waits for <paramref name="answerer" />.</summary>
        public bool IsWaiting(LinkedRound round, InboxAnswerer answerer) => answerer switch
        {
            InboxAnswerer.Reader => round.IsWantedFromReader,
            InboxAnswerer.Team => round is { IsWaiting: true, TeamId: { } teamId } && DispatchedTeams.Contains(teamId),
            InboxAnswerer.Others => round.IsWaiting,
            _ => false,
        };
    }
}
