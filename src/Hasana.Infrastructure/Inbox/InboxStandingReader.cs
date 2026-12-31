using Hasana.Application.Inbox;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class InboxStandingReader(HasanaDbContext db, IStatusOwings owings, TimeProvider clock) : IInboxStandingReader
{
    public async Task<IReadOnlyDictionary<long, AskedStanding>> ReadAsync(IReadOnlyList<InboxItem> items, CancellationToken cancellationToken)
    {
        List<ItemFacts> facts = items.Select(item => new ItemFacts(item, NoticeFacts.Of(item.Kind))).ToList();
        List<LinkedRound> rounds =
        [
            .. await ReadReviewRoundsAsync(ItemIdsAbout(facts, InboxSubject.Review), cancellationToken),
            .. await ReadDecisionRoundsAsync(ItemIdsAbout(facts, InboxSubject.Decision), cancellationToken),
            .. await ReadWizardRoundsAsync(facts.Where(entry => entry.Facts.Subject == InboxSubject.WizardRound).Select(entry => entry.Item).ToList(), cancellationToken),
        ];
        StandingContext context = new(
            rounds.ToLookup(round => round.InboxItemId),
            await ReadPausedAsync(facts.Where(entry => entry.Facts.Subject is InboxSubject.Assignment or InboxSubject.Request).Select(entry => entry.Item.TaskId).OfType<long>().Distinct().ToArray(), cancellationToken),
            await ReadDispatchedTeamsAsync(facts.Where(entry => entry.Facts.Answerer == InboxAnswerer.Team).Select(entry => entry.Item.RecipientId).Distinct().ToArray(), cancellationToken),
            await ReadOwingAsync(facts.Where(entry => entry.Facts.Subject == InboxSubject.StatusUpdate).Select(entry => entry.Item.ProjectId).OfType<long>().Distinct().ToArray(), cancellationToken),
            await ReadAskingGoalsAsync(facts.Where(entry => entry.Facts.Subject == InboxSubject.GoalReminder).Select(entry => entry.Item).ToList(), cancellationToken),
            await ReadLateMilestonesAsync(facts.Where(entry => entry.Facts.Subject == InboxSubject.Milestone).Select(entry => entry.Item.TaskId).OfType<long>().Distinct().ToArray(), cancellationToken),
            await ReadLateProjectsAsync(facts.Where(entry => entry.Facts.Subject == InboxSubject.TargetFinish).Select(entry => entry.Item.ProjectId).OfType<long>().Distinct().ToArray(), cancellationToken),
            await ReadDueTasksAsync(facts.Where(entry => entry.Facts.Subject == InboxSubject.DueDate).Select(entry => entry.Item.TaskId).OfType<long>().Distinct().ToArray(), cancellationToken),
            await ReadBrokenChecksAsync(facts.Where(entry => entry.Facts.Subject == InboxSubject.DailyCheck).Select(entry => entry.Item.DailyCheckId).OfType<long>().Distinct().ToArray(), cancellationToken));
        return facts.ToDictionary(entry => entry.Item.Id, entry => StandingOf(entry, context));
    }

    private static long[] ItemIdsAbout(List<ItemFacts> facts, InboxSubject subject) =>
        facts.Where(entry => entry.Facts.Subject == subject).Select(entry => entry.Item.Id).ToArray();

    private static AskedStanding StandingOf(ItemFacts entry, StandingContext context) => entry.Facts.Subject switch
    {
        InboxSubject.Review or InboxSubject.Decision or InboxSubject.WizardRound => StandingOfRounds(entry, context),
        InboxSubject.Assignment => new AskedStanding(null, StandingOfAssignment(entry.Item, context)),
        InboxSubject.Intake => new AskedStanding(null, StandingInIntake(entry.Item, context)),
        InboxSubject.StatusUpdate => new AskedStanding(null, IsStatusUpdateWaiting(entry, context) ? default : InboxItemStanding.SETTLED),
        InboxSubject.GoalReminder => new AskedStanding(null, IsGoalWaiting(entry.Item, context) ? default : InboxItemStanding.SETTLED),
        InboxSubject.Milestone => new AskedStanding(null, entry.Item.TaskId is { } taskId && context.LateMilestones.Contains(taskId) ? default : InboxItemStanding.SETTLED),
        InboxSubject.TargetFinish => new AskedStanding(null, entry.Item.ProjectId is { } projectId && context.LateProjects.Contains(projectId) ? default : InboxItemStanding.SETTLED),
        InboxSubject.DueDate => new AskedStanding(null, entry.Item.Task is { } task && task.AssigneeId == entry.Item.RecipientId && context.DueTasks.Contains(task.Id) ? InboxItemStanding.DueOn(task.DueDate, moreCount: 0) : InboxItemStanding.SETTLED),
        InboxSubject.Rule => new AskedStanding(null, entry.Item.Rule is { RemovedAt: null, Health: not RuleHealth.Works } ? default : InboxItemStanding.SETTLED),
        InboxSubject.DailyCheck => new AskedStanding(null, entry.Item.DailyCheckId is { } checkId && context.BrokenChecks.Contains(checkId) ? default : InboxItemStanding.SETTLED),
        InboxSubject.Request => new AskedStanding(null, entry.Item.Task is { IsClosed: false } request ? DueUnlessPaused(request, context) : default),
        _ => default,
    };

    /// <summary>The round still waiting that is due first and how many more wait, else the first round.</summary>
    private static AskedStanding StandingOfRounds(ItemFacts entry, StandingContext context)
    {
        List<LinkedRound> rounds = context.Rounds[entry.Item.Id].OrderBy(round => round.DueDate).ThenBy(round => round.RoundId).ToList();
        List<LinkedRound> waiting = rounds.Where(round => context.IsWaiting(round, entry)).ToList();
        int moreCount = Math.Max(waiting.Count - 1, 0);
        LinkedRound? shown = waiting.FirstOrDefault() ?? rounds.FirstOrDefault();
        string? asked = shown?.Label.NullIfBlank();
        string? note = shown?.Note.NullIfBlank();
        if (entry.Facts.Answerer is not (InboxAnswerer.Reader or InboxAnswerer.Team))
            return new AskedStanding(asked, InboxItemStanding.DueOn(null, moreCount), note, shown?.Heading);

        return new AskedStanding(asked, waiting.Count == 0 ? InboxItemStanding.SETTLED : InboxItemStanding.DueOn(waiting[0].DueDate, moreCount), note, shown?.Heading);
    }

    private static InboxItemStanding StandingOfAssignment(InboxItem item, StandingContext context) =>
        item.Task is { IsClosed: false } task && task.AssigneeId == item.RecipientId ? DueUnlessPaused(task, context) : InboxItemStanding.SETTLED;

    private static InboxItemStanding DueUnlessPaused(TaskItem task, StandingContext context) =>
        InboxItemStanding.DueOn(context.PausedTasks.Contains(task.Id) ? null : task.DueDate, moreCount: 0);

    /// <summary>Whether the project still owes a Status update that, when the reader is asked for it, is not another owner's to post.</summary>
    private static bool IsStatusUpdateWaiting(ItemFacts entry, StandingContext context) =>
        entry.Item.ProjectId is { } id && context.OwingProjects.TryGetValue(id, out long? ownerId)
                                       && (entry.Facts.Answerer == InboxAnswerer.Others || ownerId is null || ownerId == entry.Item.RecipientId);

    /// <summary>Whether what the goal asked is still to be done and is not another owner's to do.</summary>
    private static bool IsGoalWaiting(InboxItem item, StandingContext context) =>
        context.AskingGoals.TryGetValue(item.Id, out long? ownerId) && (ownerId is null || ownerId == item.RecipientId);

    /// <summary>What is asked over a task in the Intake of the team the item names, which another team's Intake no longer asks.</summary>
    private static InboxItemStanding StandingInIntake(InboxItem item, StandingContext context) =>
        item.Task is { IsInIntake: true, AssigneeTeamId: { } teamId } task && teamId == item.TeamId && context.DispatchedTeams.Contains((item.RecipientId, teamId))
            ? InboxItemStanding.RequestedFor(task.RequestedDate)
            : InboxItemStanding.SETTLED;

    private async Task<List<LinkedRound>> ReadReviewRoundsAsync(long[] itemIds, CancellationToken cancellationToken)
    {
        if (itemIds.Length == 0)
            return [];

        IQueryable<ReviewRound> waiting = db.WaitingReviewRounds();
        var links = await db.InboxItemReviewRounds.AsNoTracking()
            .Where(link => itemIds.Contains(link.InboxItemId))
            .Select(link => new
            {
                link.ReviewRound.DeliverableId,
                Round = new LinkedRound(
                    link.InboxItemId,
                    link.ReviewRoundId,
                    string.Empty,
                    link.ReviewRound.DueDate,
                    link.ReviewRound.Deliverable.TeamId,
                    waiting.Any(round => round.Id == link.ReviewRoundId),
                    link.ReviewRound.Deliverable.Reviewers.Any(reviewer => reviewer.PersonId == link.InboxItem.RecipientId && reviewer.IsAwaited))
                { Note = link.ReviewRound.Note },
            })
            .ToListAsync(cancellationToken);
        IReadOnlyDictionary<long, DeliverableHeading> headings = await db.ReadHeadingsAsync(links.Select(link => link.DeliverableId).Distinct().ToList(), cancellationToken);
        return links.Select(link => link.Round with { Heading = headings.TryGetValue(link.DeliverableId, out DeliverableHeading heading) && heading.IsTelling ? heading : null }).ToList();
    }

    private async Task<List<LinkedRound>> ReadDecisionRoundsAsync(long[] itemIds, CancellationToken cancellationToken)
    {
        if (itemIds.Length == 0)
            return [];

        IQueryable<DecisionRound> waiting = db.WaitingDecisionRounds();
        return await db.InboxItemDecisionRounds.AsNoTracking()
            .Where(link => itemIds.Contains(link.InboxItemId))
            .Select(link => new LinkedRound(
                link.InboxItemId,
                link.DecisionRoundId,
                link.DecisionRound.Question,
                link.DecisionRound.AnswerBy,
                link.DecisionRound.TeamId,
                waiting.Any(round => round.Id == link.DecisionRoundId),
                link.DecisionRound.DeciderId == link.InboxItem.RecipientId))
            .ToListAsync(cancellationToken);
    }

    private async Task<IEnumerable<LinkedRound>> ReadWizardRoundsAsync(List<InboxItem> items, CancellationToken cancellationToken)
    {
        long[] roundIds = items.Select(item => item.WizardRoundId).OfType<long>().Distinct().ToArray();
        if (roundIds.Length == 0)
            return [];

        long[] recipientIds = items.Select(item => item.RecipientId).Distinct().ToArray();
        ILookup<long, long> waited = (await db.WaitingWizardAsks().Where(ask => roundIds.Contains(ask.RoundId) && recipientIds.Contains(ask.PersonId)).Select(ask => new { ask.RoundId, ask.PersonId })
            .ToListAsync(cancellationToken)).ToLookup(ask => ask.RoundId, ask => ask.PersonId);
        Dictionary<long, string> titles = await db.TaskWizardRounds.Where(round => roundIds.Contains(round.AttachmentId)).ToDictionaryAsync(round => round.AttachmentId, round => round.Title, cancellationToken);
        return items.Where(item => item.WizardRoundId is { } roundId && titles.ContainsKey(roundId))
            .Select(item => (Item: item, RoundId: item.WizardRoundId!.Value))
            .Select(pair => new LinkedRound(pair.Item.Id, pair.RoundId, titles[pair.RoundId], null, null, waited.Contains(pair.RoundId), waited[pair.RoundId].Contains(pair.Item.RecipientId)));
    }

    private async Task<HashSet<long>> ReadPausedAsync(long[] taskIds, CancellationToken cancellationToken) =>
        taskIds.Length == 0 ? [] : await db.OpenDueDatePauses.Where(pause => taskIds.Contains(pause.TaskId)).Select(pause => pause.TaskId).ToHashSetAsync(cancellationToken);

    /// <summary>Those of the projects that owe a Status update due today or late, by id, each with the id of its owner.</summary>
    private async Task<Dictionary<long, long?>> ReadOwingAsync(long[] projectIds, CancellationToken cancellationToken)
    {
        if (projectIds.Length == 0 || await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar)
            return [];

        IQueryable<Project> asked = db.Projects.AsNoTracking().Where(project => projectIds.Contains(project.Id));
        long[] owingIds = (await owings.ReadAsync(asked, calendar, cancellationToken)).Select(owing => owing.Project.Id).ToArray();
        return await asked.Where(project => owingIds.Contains(project.Id)).ToDictionaryAsync(project => project.Id, project => project.OwnerId, cancellationToken);
    }

    /// <summary>Those of the reminders among <paramref name="items" /> whose goal is open and still waits for what they ask, by id, each with the id of the goal's owner.</summary>
    private async Task<Dictionary<long, long?>> ReadAskingGoalsAsync(IReadOnlyList<InboxItem> items, CancellationToken cancellationToken)
    {
        if (items.Count == 0 || await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar)
            return [];

        long[] goalIds = items.Select(item => item.GoalId).OfType<long>().Distinct().ToArray();
        Dictionary<long, GoalReminders> open = await db.Goals.AsNoTracking().Where(goal => goalIds.Contains(goal.Id) && goal.ClosingUpdateId == null).Select(GoalReminders.FROM_GOAL)
            .ToDictionaryAsync(reminders => reminders.GoalId, cancellationToken);
        return items.Where(item => item.GoalId is { } goalId && open.TryGetValue(goalId, out GoalReminders? reminders) && reminders.IsWaiting(item, calendar))
            .ToDictionary(item => item.Id, item => open[item.GoalId!.Value].OwnerId);
    }

    /// <summary>Those of the tasks that are open and due today or late, with a Due date that is not paused.</summary>
    private async Task<HashSet<long>> ReadDueTasksAsync(long[] taskIds, CancellationToken cancellationToken) =>
        taskIds.Length == 0 || await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar
            ? []
            : await db.TasksLateOn(calendar.Today.AddDays(1)).Where(task => taskIds.Contains(task.Id)).Select(task => task.Id).ToHashSetAsync(cancellationToken);

    /// <summary>Those of the Daily checks that cannot run.</summary>
    private async Task<HashSet<long>> ReadBrokenChecksAsync(long[] checkIds, CancellationToken cancellationToken) =>
        checkIds.Length == 0 ? [] : await db.DailyChecks.Where(check => checkIds.Contains(check.Id) && check.Problem != null).Select(check => check.Id).ToHashSetAsync(cancellationToken);

    /// <summary>Those of the tasks that are open Milestones past their date.</summary>
    private async Task<HashSet<long>> ReadLateMilestonesAsync(long[] taskIds, CancellationToken cancellationToken) =>
        taskIds.Length == 0 || await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar
            ? []
            : await db.Tasks.Where(task => taskIds.Contains(task.Id)).Where(TaskItem.LateMilestoneOn(calendar.Today)).Select(task => task.Id).ToHashSetAsync(cancellationToken);

    /// <summary>Those of the projects in work that are past their Target finish.</summary>
    private async Task<HashSet<long>> ReadLateProjectsAsync(long[] projectIds, CancellationToken cancellationToken) =>
        projectIds.Length == 0 || await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar
            ? []
            : await db.Projects.Where(project => projectIds.Contains(project.Id)).Where(Project.IS_IN_WORK).Where(Project.LateOn(calendar.Today)).Select(project => project.Id)
                .ToHashSetAsync(cancellationToken);

    /// <summary>The ids of the teams whose Intake each of the people triages and whose requests they route, with the person's.</summary>
    private async Task<HashSet<(long PersonId, long TeamId)>> ReadDispatchedTeamsAsync(long[] personIds, CancellationToken cancellationToken)
    {
        if (personIds.Length == 0)
            return [];

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        IReadOnlyDictionary<long, WorkspaceStanding> standings = personIds is [{ } personId]
            ? new Dictionary<long, WorkspaceStanding> { { personId, await db.ReadStandingAsync(personId, cancellationToken) } }
            : await db.ReadStandingsAsync(personIds, cancellationToken);
        return standings.SelectMany(own => tree.TeamsWith(TeamRight.Dispatch, own.Value), (own, teamId) => (own.Key, teamId)).ToHashSet();
    }

    private readonly record struct ItemFacts(InboxItem Item, NoticeFacts Facts);

    /// <summary>A Review, Decision or Wizard round an item is about: whether it waits for an answer, and whether one of the item's recipient is still missing.</summary>
    private sealed record LinkedRound(long InboxItemId, long RoundId, string Label, DateOnly? DueDate, long? TeamId, bool IsWaiting, bool IsWantedFromRecipient)
    {
        /// <summary>What the asker wrote with a Review round; empty for none.</summary>
        public string Note { get; init; } = string.Empty;

        /// <summary>What tells the Deliverable of a Review round from others; null for any other round and for one without a name that is alone.</summary>
        public DeliverableHeading? Heading { get; init; }
    }

    private sealed record StandingContext(ILookup<long, LinkedRound> Rounds, HashSet<long> PausedTasks, HashSet<(long PersonId, long TeamId)> DispatchedTeams, Dictionary<long, long?> OwingProjects, Dictionary<long, long?> AskingGoals,
        HashSet<long> LateMilestones, HashSet<long> LateProjects, HashSet<long> DueTasks, HashSet<long> BrokenChecks)
    {
        /// <summary>Whether <paramref name="round" /> still waits for whose answer <paramref name="entry" /> waits for.</summary>
        public bool IsWaiting(LinkedRound round, ItemFacts entry) => entry.Facts.Answerer switch
        {
            InboxAnswerer.Reader => round is { IsWaiting: true, IsWantedFromRecipient: true },
            InboxAnswerer.Team => round is { IsWaiting: true, TeamId: { } teamId } && DispatchedTeams.Contains((entry.Item.RecipientId, teamId)),
            InboxAnswerer.Others => round.IsWaiting,
            _ => false,
        };
    }
}
