using Hasana.Application.Inbox;
using Hasana.Domain.Activity;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class InboxStandingReader(HasanaDbContext db, IStatusOwings owings, TimeProvider clock) : IInboxStandingReader
{
    public async Task<IReadOnlyDictionary<long, AskedStanding>> ReadAsync(long personId, IReadOnlyList<InboxItem> items, CancellationToken cancellationToken)
    {
        List<ItemFacts> facts = items.Select(item => new ItemFacts(item, NoticeFacts.Of(item.Kind))).ToList();
        List<LinkedRound> rounds =
        [
            .. await ReadReviewRoundsAsync(personId, ItemIdsAbout(facts, InboxSubject.Review), cancellationToken),
            .. await ReadDecisionRoundsAsync(personId, ItemIdsAbout(facts, InboxSubject.Decision), cancellationToken),
            .. await ReadWizardRoundsAsync(personId, facts.Where(entry => entry.Facts.Subject == InboxSubject.WizardRound).Select(entry => entry.Item).ToList(), cancellationToken),
        ];
        StandingContext context = new(
            personId,
            rounds.ToLookup(round => round.InboxItemId),
            await ReadPausedAsync(facts.Where(entry => entry.Facts.Subject is InboxSubject.Assignment or InboxSubject.Request).Select(entry => entry.Item.TaskId).OfType<long>().Distinct().ToArray(), cancellationToken),
            facts.Any(entry => entry.Facts.Answerer == InboxAnswerer.Team) ? await ReadDispatchedTeamsAsync(personId, cancellationToken) : [],
            await ReadOwingAsync(facts.Where(entry => entry.Facts.Subject == InboxSubject.StatusUpdate).Select(entry => entry.Item.ProjectId).OfType<long>().Distinct().ToArray(), cancellationToken),
            await ReadAskingGoalsAsync(facts.Where(entry => entry.Facts.Subject == InboxSubject.GoalReminder).Select(entry => entry.Item).ToList(), cancellationToken),
            await ReadLateMilestonesAsync(facts.Where(entry => entry.Facts.Subject == InboxSubject.Milestone).Select(entry => entry.Item.TaskId).OfType<long>().Distinct().ToArray(), cancellationToken),
            await ReadLateProjectsAsync(facts.Where(entry => entry.Facts.Subject == InboxSubject.TargetFinish).Select(entry => entry.Item.ProjectId).OfType<long>().Distinct().ToArray(), cancellationToken),
            await ReadDueTasksAsync(facts.Where(entry => entry.Facts.Subject == InboxSubject.DueDate).Select(entry => entry.Item.TaskId).OfType<long>().Distinct().ToArray(), cancellationToken));
        long[] declineIds = items.Where(item => item.Kind == NoticeKind.ReviewDeclined).Select(item => item.Id).ToArray();
        IReadOnlyDictionary<long, string?> reasons = await db.ReadReasonsAsync(declineIds, [ActivityKind.ReviewDeclined], cancellationToken);
        return facts.ToDictionary(entry => entry.Item.Id, entry => StandingOf(entry, context) is { } standing && reasons.TryGetValue(entry.Item.Id, out string? reason) ? standing with { Note = reason } : standing);
    }

    private static long[] ItemIdsAbout(List<ItemFacts> facts, InboxSubject subject) =>
        facts.Where(entry => entry.Facts.Subject == subject).Select(entry => entry.Item.Id).ToArray();

    private static AskedStanding StandingOf(ItemFacts entry, StandingContext context) => entry.Facts.Subject switch
    {
        InboxSubject.Review or InboxSubject.Decision or InboxSubject.WizardRound => StandingOfRounds(entry, context),
        InboxSubject.Assignment => new AskedStanding(null, StandingOfAssignment(entry.Item.Task, context)),
        InboxSubject.Intake => new AskedStanding(null, StandingInIntake(entry.Item.Task, context)),
        InboxSubject.StatusUpdate => new AskedStanding(null, IsStatusUpdateWaiting(entry, context) ? default : InboxItemStanding.SETTLED),
        InboxSubject.GoalReminder => new AskedStanding(null, IsGoalWaiting(entry.Item, context) ? default : InboxItemStanding.SETTLED),
        InboxSubject.Milestone => new AskedStanding(null, entry.Item.TaskId is { } taskId && context.LateMilestones.Contains(taskId) ? default : InboxItemStanding.SETTLED),
        InboxSubject.TargetFinish => new AskedStanding(null, entry.Item.ProjectId is { } projectId && context.LateProjects.Contains(projectId) ? default : InboxItemStanding.SETTLED),
        InboxSubject.DueDate => new AskedStanding(null, entry.Item.Task is { } task && task.AssigneeId == context.PersonId && context.DueTasks.Contains(task.Id) ? InboxItemStanding.DueOn(task.DueDate, moreCount: 0) : InboxItemStanding.SETTLED),
        InboxSubject.Request => new AskedStanding(null, entry.Item.Task is { IsClosed: false } request ? DueUnlessPaused(request, context) : default),
        _ => default,
    };

    /// <summary>The round still waiting that is due first and how many more wait, else the first round.</summary>
    private static AskedStanding StandingOfRounds(ItemFacts entry, StandingContext context)
    {
        InboxAnswerer answerer = entry.Facts.Answerer;
        List<LinkedRound> rounds = context.Rounds[entry.Item.Id].OrderBy(round => round.DueDate).ThenBy(round => round.RoundId).ToList();
        List<LinkedRound> waiting = rounds.Where(round => context.IsWaiting(round, answerer)).ToList();
        int moreCount = Math.Max(waiting.Count - 1, 0);
        LinkedRound? shown = waiting.FirstOrDefault() ?? rounds.FirstOrDefault();
        string? asked = shown?.Label.NullIfBlank();
        string? note = shown?.Note.NullIfBlank();
        if (answerer is not (InboxAnswerer.Reader or InboxAnswerer.Team))
            return new AskedStanding(asked, InboxItemStanding.DueOn(null, moreCount), note);

        return new AskedStanding(asked, waiting.Count == 0 ? InboxItemStanding.SETTLED : InboxItemStanding.DueOn(waiting[0].DueDate, moreCount), note);
    }

    private static InboxItemStanding StandingOfAssignment(TaskItem? task, StandingContext context)
    {
        if (task is null || task.IsClosed || task.AssigneeId != context.PersonId)
            return InboxItemStanding.SETTLED;

        return DueUnlessPaused(task, context);
    }

    private static InboxItemStanding DueUnlessPaused(TaskItem task, StandingContext context) =>
        InboxItemStanding.DueOn(context.PausedTasks.Contains(task.Id) ? null : task.DueDate, moreCount: 0);

    /// <summary>Whether the project still owes a Status update that, when the reader is asked for it, is not another owner's to post.</summary>
    private static bool IsStatusUpdateWaiting(ItemFacts entry, StandingContext context) =>
        entry.Item.ProjectId is { } id && context.OwingProjects.TryGetValue(id, out long? ownerId)
                                       && (entry.Facts.Answerer == InboxAnswerer.Others || ownerId is null || ownerId == context.PersonId);

    /// <summary>Whether what the goal asked is still to be done and is not another owner's to do.</summary>
    private static bool IsGoalWaiting(InboxItem item, StandingContext context) =>
        context.AskingGoals.TryGetValue(item.Id, out long? ownerId) && (ownerId is null || ownerId == context.PersonId);

    private static InboxItemStanding StandingInIntake(TaskItem? task, StandingContext context) =>
        task is { IsInIntake: true, AssigneeTeamId: { } teamId } && context.DispatchedTeams.Contains(teamId)
            ? InboxItemStanding.RequestedFor(task.RequestedDate)
            : InboxItemStanding.SETTLED;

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
                wanted.Any(round => round.Id == link.ReviewRoundId))
            { Note = link.ReviewRound.Note })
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

    private async Task<IEnumerable<LinkedRound>> ReadWizardRoundsAsync(long personId, List<InboxItem> items, CancellationToken cancellationToken)
    {
        long[] roundIds = items.Select(item => item.WizardRoundId).OfType<long>().Distinct().ToArray();
        if (roundIds.Length == 0)
            return [];

        IQueryable<WizardAsk> wanted = db.WaitingWizardAsks().Where(ask => ask.PersonId == personId);
        var rounds = await db.TaskWizardRounds.Where(round => roundIds.Contains(round.AttachmentId))
            .Select(round => new { round.AttachmentId, round.Title, IsWanted = wanted.Any(ask => ask.RoundId == round.AttachmentId) })
            .ToDictionaryAsync(round => round.AttachmentId, cancellationToken);
        return items.Where(item => item.WizardRoundId is { } roundId && rounds.ContainsKey(roundId))
            .Select(item => (Item: item, Round: rounds[item.WizardRoundId!.Value]))
            .Select(pair => new LinkedRound(pair.Item.Id, pair.Round.AttachmentId, pair.Round.Title, null, null, pair.Round.IsWanted, pair.Round.IsWanted));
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

    /// <summary>The ids of the teams whose Intake the person triages and whose requests they route.</summary>
    private async Task<HashSet<long>> ReadDispatchedTeamsAsync(long personId, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        WorkspaceStanding standing = await db.ReadStandingAsync(personId, cancellationToken);
        return tree.TeamIds.Where(teamId => tree.RightsIn(teamId, standing).Has(TeamRight.Dispatch)).ToHashSet();
    }

    private readonly record struct ItemFacts(InboxItem Item, NoticeFacts Facts);

    /// <summary>A Review, Decision or Wizard round an item is about: whether it waits for an answer, and whether for the reader's own.</summary>
    private sealed record LinkedRound(long InboxItemId, long RoundId, string Label, DateOnly? DueDate, long? TeamId, bool IsWaiting, bool IsWantedFromReader)
    {
        /// <summary>What the asker wrote with a Review round; empty for none.</summary>
        public string Note { get; init; } = string.Empty;
    }

    private sealed record StandingContext(long PersonId, ILookup<long, LinkedRound> Rounds, HashSet<long> PausedTasks, HashSet<long> DispatchedTeams, Dictionary<long, long?> OwingProjects, Dictionary<long, long?> AskingGoals,
        HashSet<long> LateMilestones, HashSet<long> LateProjects, HashSet<long> DueTasks)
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
