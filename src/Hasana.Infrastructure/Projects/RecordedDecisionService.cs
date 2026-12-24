using Hasana.Application.Attachments;
using Hasana.Application.Calendar;
using Hasana.Application.Decisions;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Calendar;
using Hasana.Domain.Comments;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class RecordedDecisionService(
    HasanaDbContext db,
    IWorkChanges changes,
    IProjectAccess access,
    ITaskAccess tasks,
    IVisibility visibility,
    IRichText richText,
    IMarkdownText markdownText,
    IProjectActivityLog activity,
    IActivityLog taskActivity,
    IRecordedDecisionLog history,
    INoticeProducer notices,
    IWorkingCalendarService calendars,
    IRecordedDecisionTasks linkedTasks,
    ISupersededDecisions superseding,
    ISupersedingNotices supersedingNotices,
    ISupersededDecisionNames supersededNames,
    TimeProvider clock) : IRecordedDecisionService
{
    public async Task<RecordedDecisionView> GetAsync(long recordedDecisionId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        RecordedDecision decision = await db.ReadableRecordedDecisions(scope).AsNoTracking().ForSummary()
                                        .Include(item => item.Project)
                                        .Include(item => item.Tasks)
                                        .Include(item => item.Supersedes)
                                        .AsSplitQuery()
                                        .SingleOrDefaultAsync(item => item.Id == recordedDecisionId, cancellationToken)
                                    ?? throw new RefusedException(Refusal.UnknownRecordedDecision);
        bool canEdit = await access.CanWorkAsync(decision.Project.TeamId, cancellationToken);
        long[] linkedIds = decision.Tasks.Select(link => link.TaskId).ToArray();
        LinkedTasks linked = await linkedTasks.ReadAsync(scope, linkedIds, cancellationToken);
        List<Attachment> attachments = await db.Attachments.AsNoTracking().Include(attachment => attachment.AddedBy)
            .Where(attachment => attachment.RecordedDecisionId == recordedDecisionId).ToListAsync(cancellationToken);
        (string why, string whyHtml) = await richText.ShowAsync(decision.Why, canEdit, cancellationToken);
        RecordedDecisionHistory pastChanges = await ReadHistoryAsync(scope, new RecordedDecisionHistoryQuery { RecordedDecisionId = recordedDecisionId }, cancellationToken);
        long[] earlierIds = decision.Supersedes.Select(link => link.EarlierDecisionId).OfType<long>().ToArray();
        long[] requestIds = decision.Supersedes.Select(link => link.RequestId).OfType<long>().ToArray();
        SupersededNames earlier = await supersededNames.ReadAsync(earlierIds, requestIds, cancellationToken);
        List<SupersededDecisionView> supersedes = [.. earlierIds.Select(earlier.OfDecision), .. requestIds.Select(earlier.OfRequest)];
        return RecordedDecisionView.From(decision, new RecordedDecisionReadout(canEdit, why, whyHtml, linked.Distinct(linkedIds), AttachmentView.ListOf(attachments, _ => canEdit), pastChanges, supersedes));
    }

    public async Task<RecordedDecisionHistory> GetHistoryAsync(RecordedDecisionHistoryQuery query, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if (!await db.ReadableRecordedDecisions(scope).AnyAsync(decision => decision.Id == query.RecordedDecisionId, cancellationToken))
            throw new RefusedException(Refusal.UnknownRecordedDecision);

        return await ReadHistoryAsync(scope, query, cancellationToken);
    }

    public async Task<string> GetWhyBeforeAsync(long changeId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<long> readable = db.ReadableRecordedDecisions(scope).Select(decision => decision.Id);
        string whyBefore = await db.RecordedDecisionChanges.Where(change => change.Id == changeId && change.FromWhy != null && readable.Contains(change.DecisionId))
                                .Select(change => change.FromWhy).SingleOrDefaultAsync(cancellationToken)
                            ?? throw new RefusedException(Refusal.UnknownRecordedDecision);
        return await richText.RenderAsync(whyBefore, cancellationToken);
    }

    public async Task<IReadOnlyList<RecordedDecisionSummary>> GetForTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        await tasks.RequireReadAsync(taskId, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        long[] taskIds = [taskId, .. await linkedTasks.MergedIntoAsync(taskId, cancellationToken)];
        List<RecordedDecision> linked = await db.ReadableRecordedDecisions(scope).AsNoTracking().ForSummary()
            .Where(decision => decision.Tasks.Any(link => taskIds.Contains(link.TaskId)))
            .OrderBy(decision => decision.WithdrawnAt != null).ThenByDescending(decision => decision.ListedAt).ThenByDescending(decision => decision.Id)
            .ToListAsync(cancellationToken);
        return linked.Select(RecordedDecisionSummary.From).ToList();
    }

    public async Task<long> RecordAsync(RecordDecisionForm form, CancellationToken cancellationToken)
    {
        await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
        Content content = await CheckAsync(form, cancellationToken);
        RecordedDecision recorded = null!;
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            recorded = new RecordedDecision
            {
                ProjectId = form.ProjectId,
                What = content.What,
                Why = content.Why.Value,
                RecordedAt = content.Calendar.Now,
                Deciders = (await RequireDecidersAsync(form.DeciderIds, [], cancellationToken)).Select(personId => new RecordedDecisionDecider { PersonId = personId }).ToList(),
                Tasks = (await RequireReadableTasksAsync(form.TaskIds, cancellationToken)).Select(taskId => new RecordedDecisionTask { TaskId = taskId }).ToList(),
            };
            recorded.DecideOn(form.DecidedOn!.Value, content.Calendar);
            SupersedingPlan plan = await superseding.PlanAsync(recorded, form, cancellationToken);
            db.RecordedDecisions.Add(recorded);
            history.Record(recorded, RecordedDecisionChangeKind.Recorded);
            activity.Record(form.ProjectId, new ProjectActivityChange(ProjectActivityKind.DecisionRecorded) { ToLabelOrName = recorded.What });
            await superseding.ApplyAsync(recorded, plan, cancellationToken);
            RecordLinked(recorded, recorded.Tasks.Select(link => link.TaskId));
            await notices.ProduceRecordedDecisionMentionsAsync(recorded, content.Mentions, cancellationToken);
        }, cancellationToken);
        return recorded.Id;
    }

    public async Task EditAsync(RecordedDecisionEditForm form, CancellationToken cancellationToken)
    {
        await access.RequireWorkOnProjectAsync(await FindProjectIdAsync(form.RecordedDecisionId, cancellationToken), cancellationToken);
        Content content = await CheckAsync(form, cancellationToken);
        string? seen = await db.RecordedDecisions.Where(decision => decision.Id == form.RecordedDecisionId).Select(decision => decision.Why).SingleOrDefaultAsync(cancellationToken);
        IReadOnlyList<MentionLink> seenMentions = seen?.Mentions(cancellationToken) ?? [];
        await ChangeAsync(form.RecordedDecisionId, async decision =>
        {
            List<long> deciderIds = await RequireDecidersAsync(form.DeciderIds, decision.Deciders.Select(decider => decider.PersonId).ToList(), cancellationToken);
            List<long> picked = await RequireReadableTasksAsync(form.TaskIds, cancellationToken);
            LinkedTasks stored = await linkedTasks.ReadAsync(await visibility.GetScopeAsync(cancellationToken), decision.Tasks.Select(link => link.TaskId).ToArray(), cancellationToken);
            List<long> unlinked = decision.Tasks.Select(link => link.TaskId)
                .Where(taskId => !stored.ViewOf(taskId).IsHidden && !picked.Contains(stored.SurvivorOf(taskId))).ToList();
            List<long> kept = decision.Tasks.Select(link => link.TaskId).Except(unlinked).ToList();
            List<long> linked = picked.Where(taskId => kept.All(keptId => stored.SurvivorOf(keptId) != taskId)).ToList();
            if (kept.Count + linked.Count > RecordedDecisionContentBase.MAX_TASKS)
                throw new RefusedException(Refusal.TooManyRecordedDecisionLinks);

            SupersedingPlan plan = await superseding.PlanAsync(decision, form, cancellationToken);
            if (decision.What == content.What && decision.Why == content.Why.Value && decision.DecidedOn == form.DecidedOn && linked.Count == 0 && unlinked.Count == 0 && plan.IsEmpty
                && decision.Deciders.Select(decider => decider.PersonId).ToHashSet().SetEquals(deciderIds))
                return;

            if (await db.RecordedDecisionChanges.Where(change => change.DecisionId == decision.Id).MaxAsync(change => change.Id, cancellationToken) != form.SeenChangeId)
                throw new RefusedException(Refusal.RecordedDecisionChanged);

            RecordedDecisionChange edited = history.Record(decision, RecordedDecisionChangeKind.Edited);
            edited.FromWhat = decision.What;
            edited.FromWhy = decision.Why;
            edited.FromDecidedOn = decision.DecidedOn;
            edited.FromDeciders = string.Join(RecordedDecisionChange.NAME_SEPARATOR, decision.Deciders.Select(decider => decider.Person.Name).Order(StringComparer.CurrentCultureIgnoreCase));
            edited.LinkedTaskIds = linked.ToArray();
            edited.UnlinkedTaskIds = unlinked.ToArray();
            edited.SupersededDecisionIds = plan.Added.Select(link => link.EarlierDecision?.Id).OfType<long>().ToArray();
            edited.SupersededRequestIds = plan.Added.Select(link => link.Request?.Id).OfType<long>().ToArray();
            edited.UnsupersededDecisionIds = plan.Removed.Select(link => link.EarlierDecisionId).OfType<long>().ToArray();
            edited.UnsupersededRequestIds = plan.Removed.Select(link => link.RequestId).OfType<long>().ToArray();
            string previous = decision.Why;
            decision.What = content.What;
            decision.Why = content.Why.Value;
            if (decision.DecidedOn != form.DecidedOn)
                decision.DecideOn(form.DecidedOn!.Value, content.Calendar);

            decision.Deciders.RemoveAll(decider => !deciderIds.Contains(decider.PersonId));
            decision.Deciders.AddRange(deciderIds.Where(personId => decision.Deciders.All(decider => decider.PersonId != personId)).Select(personId => new RecordedDecisionDecider { PersonId = personId }));
            decision.Tasks.RemoveAll(link => unlinked.Contains(link.TaskId));
            decision.Tasks.AddRange(linked.Select(taskId => new RecordedDecisionTask { TaskId = taskId }));
            RecordLinked(decision, linked);
            await superseding.ApplyAsync(decision, plan, cancellationToken);
            await notices.ProduceRecordedDecisionMentionsAsync(decision, content.Mentions.Except(previous == seen ? seenMentions : previous.Mentions(cancellationToken)).ToList(), cancellationToken);
        }, cancellationToken);
    }

    public Task WithdrawAsync(long recordedDecisionId, CancellationToken cancellationToken) =>
        ChangeAsync(recordedDecisionId, async decision =>
        {
            if (decision.IsWithdrawn)
                return;

            RecordedDecisionChange withdrawn = history.Record(decision, RecordedDecisionChangeKind.Withdrawn);
            decision.WithdrawnAt = withdrawn.At;
            decision.WithdrawnById = withdrawn.ActorId;
            activity.Record(decision.ProjectId, new ProjectActivityChange(ProjectActivityKind.DecisionWithdrawn) { ToLabelOrName = decision.What });
            await supersedingNotices.TellAsync(await superseding.SoleAsync(decision, cancellationToken), isStandingAgain: true, cancellationToken);
        }, cancellationToken);

    public Task ReinstateAsync(long recordedDecisionId, CancellationToken cancellationToken) =>
        ChangeAsync(recordedDecisionId, async decision =>
        {
            if (!decision.IsWithdrawn)
                return;

            RecordedDecisionChange reinstated = history.Record(decision, RecordedDecisionChangeKind.Reinstated);
            IReadOnlyList<SupersededDecision> dropped = await superseding.DropSupersededElsewhereAsync(decision, cancellationToken);
            reinstated.UnsupersededDecisionIds = dropped.Select(link => link.EarlierDecisionId).OfType<long>().ToArray();
            reinstated.UnsupersededRequestIds = dropped.Select(link => link.RequestId).OfType<long>().ToArray();
            decision.WithdrawnAt = null;
            decision.WithdrawnById = null;
            activity.Record(decision.ProjectId, new ProjectActivityChange(ProjectActivityKind.DecisionReinstated) { ToLabelOrName = decision.What });
            await supersedingNotices.TellAsync(decision.Supersedes, isStandingAgain: false, cancellationToken);
        }, cancellationToken);

    /// <summary>Tells the activity of each of <paramref name="taskIds" /> that <paramref name="decision" /> now links it.</summary>
    private void RecordLinked(RecordedDecision decision, IEnumerable<long> taskIds) =>
        taskActivity.RecordAll(taskIds, new ActivityChange(ActivityKind.RecordedDecisionLinked, To: decision.What, TargetId: decision.ProjectId));

    /// <summary>The project of the decision with <paramref name="recordedDecisionId" />; refuses with <see cref="Refusal.UnknownRecordedDecision" /> unless the caller may read it.</summary>
    private async Task<long> FindProjectIdAsync(long recordedDecisionId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.ReadableRecordedDecisions(scope).Where(decision => decision.Id == recordedDecisionId).Select(decision => (long?)decision.ProjectId).SingleOrDefaultAsync(cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownRecordedDecision);
    }

    /// <summary>Runs <paramref name="decide" /> on the decision with <paramref name="recordedDecisionId" />, read with its deciders and links, once the caller may change its project.</summary>
    private async Task ChangeAsync(long recordedDecisionId, Func<RecordedDecision, Task> decide, CancellationToken cancellationToken)
    {
        await changes.ChangeProjectAsync(await FindProjectIdAsync(recordedDecisionId, cancellationToken), async () =>
        {
            RecordedDecision decision = await db.RecordedDecisions
                                            .Include(item => item.Deciders).ThenInclude(decider => decider.Person)
                                            .Include(item => item.Tasks)
                                            .Include(item => item.Supersedes).ThenInclude(link => link.EarlierDecision)
                                            .Include(item => item.Supersedes).ThenInclude(link => link.Request!).ThenInclude(request => request.Rounds)
                                            .Include(item => item.Supersedes).ThenInclude(link => link.Request!).ThenInclude(request => request.Task)
                                            .AsSplitQuery()
                                            .SingleOrDefaultAsync(item => item.Id == recordedDecisionId, cancellationToken)
                                        ?? throw new RefusedException(Refusal.UnknownRecordedDecision);
            await decide(decision);
        }, cancellationToken);
    }

    /// <summary>What <paramref name="form" /> says, once its rules, counts and date pass.</summary>
    private async Task<Content> CheckAsync(RecordedDecisionContentBase form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (form.DeciderIds.Distinct().Count() > RecordedDecisionContentBase.MAX_DECIDERS || form.TaskIds.Distinct().Count() > RecordedDecisionContentBase.MAX_TASKS
            || form.SupersededDecisionIds.Distinct().Count() + form.SupersededRequestIds.Distinct().Count() > RecordedDecisionContentBase.MAX_SUPERSEDED)
            throw new RefusedException(Refusal.TooManyRecordedDecisionLinks);

        StoredText why = TextLimit.OF_RECORDED_DECISION_WHY.Store(form.Why, markdownText, cancellationToken);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        if (form.DecidedOn > calendar.Today)
            throw new RefusedException(Refusal.DecidedOnInFuture);

        return new Content(form.What.Trim(), why, calendar) { Mentions = why.Value.Mentions(cancellationToken) };
    }

    /// <summary>The distinct <paramref name="personIds" />, refused unless each is an active person or among <paramref name="kept" />.</summary>
    private async Task<List<long>> RequireDecidersAsync(IReadOnlyList<long> personIds, IReadOnlyList<long> kept, CancellationToken cancellationToken)
    {
        List<long> distinct = personIds.Distinct().ToList();
        int found = await db.People.CountAsync(person => distinct.Contains(person.Id) && (person.DeactivatedAt == null || kept.Contains(person.Id)), cancellationToken);
        return found == distinct.Count ? distinct : throw new RefusedException(Refusal.UnknownPerson);
    }

    /// <summary>The distinct <paramref name="taskIds" />, refused unless the caller may read each.</summary>
    private async Task<List<long>> RequireReadableTasksAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<long> distinct = taskIds.Distinct().ToList();
        int found = await db.Tasks.Where(scope.Tasks).CountAsync(task => distinct.Contains(task.Id), cancellationToken);
        return found == distinct.Count ? distinct : throw new RefusedException(Refusal.UnknownTask);
    }

    /// <summary>The page of the history of the decision <paramref name="query" /> names, the caller found to read it, naming linked tasks as the caller sees them.</summary>
    private async Task<RecordedDecisionHistory> ReadHistoryAsync(ReadScope scope, RecordedDecisionHistoryQuery query, CancellationToken cancellationToken)
    {
        List<RecordedDecisionChange> page = await db.RecordedDecisionChanges.AsNoTracking().Include(change => change.Actor)
            .Where(change => change.DecisionId == query.RecordedDecisionId && (query.BeforeChangeId == null || change.Id < query.BeforeChangeId))
            .OrderByDescending(change => change.Id)
            .Take(RecordedDecisionHistory.PAGE_SIZE + 1)
            .ToListAsync(cancellationToken);
        long[] taskIds = page.SelectMany(change => change.LinkedTaskIds.Concat(change.UnlinkedTaskIds)).Distinct().ToArray();
        LinkedTasks named = await linkedTasks.ReadAsync(scope, taskIds, cancellationToken);
        SupersededNames earlier = await supersededNames.ReadAsync(
            page.SelectMany(change => change.SupersededDecisionIds.Concat(change.UnsupersededDecisionIds)).Distinct().ToArray(),
            page.SelectMany(change => change.SupersededRequestIds.Concat(change.UnsupersededRequestIds)).Distinct().ToArray(), cancellationToken);
        return new RecordedDecisionHistory(
            page.Take(RecordedDecisionHistory.PAGE_SIZE).Select(change => RecordedDecisionChangeView.From(change, new RecordedDecisionChangeNames(named.ViewOf, earlier))).ToList(),
            page.Count > RecordedDecisionHistory.PAGE_SIZE);
    }

    /// <summary>What a form says, ready to store, with the calendar it is stored by.</summary>
    private readonly record struct Content(string What, StoredText Why, WorkingCalendar Calendar)
    {
        /// <summary>What the why mentions.</summary>
        public required IReadOnlyList<MentionLink> Mentions { get; init; }
    }
}
