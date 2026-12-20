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
    TimeProvider clock) : IRecordedDecisionService
{
    public async Task<RecordedDecisionView> GetAsync(long recordedDecisionId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        RecordedDecision decision = await Readable(scope).AsNoTracking()
                                        .Include(item => item.Project)
                                        .Include(item => item.Deciders).ThenInclude(decider => decider.Person)
                                        .Include(item => item.WithdrawnBy)
                                        .Include(item => item.Tasks).ThenInclude(link => link.Task)
                                        .AsSplitQuery()
                                        .SingleOrDefaultAsync(item => item.Id == recordedDecisionId, cancellationToken)
                                    ?? throw new RefusedException(Refusal.UnknownRecordedDecision);
        bool canEdit = await access.CanWorkAsync(decision.Project.TeamId, cancellationToken);
        long[] linkedIds = decision.Tasks.Select(link => link.TaskId).ToArray();
        HashSet<long> readable = (await db.Tasks.Where(scope.Tasks).Where(task => linkedIds.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
        List<Attachment> attachments = await db.Attachments.AsNoTracking().Include(attachment => attachment.AddedBy)
            .Where(attachment => attachment.RecordedDecisionId == recordedDecisionId).ToListAsync(cancellationToken);
        (string why, string whyHtml) = await richText.ShowAsync(decision.Why, canEdit, cancellationToken);
        RecordedDecisionHistory history = await ReadHistoryAsync(scope, new RecordedDecisionHistoryQuery { RecordedDecisionId = recordedDecisionId }, cancellationToken);
        return RecordedDecisionView.From(decision, new RecordedDecisionReadout(canEdit, why, whyHtml, readable, attachments.ToViews(_ => canEdit), history));
    }

    public async Task<RecordedDecisionHistory> GetHistoryAsync(RecordedDecisionHistoryQuery query, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if (!await Readable(scope).AnyAsync(decision => decision.Id == query.RecordedDecisionId, cancellationToken))
            throw new RefusedException(Refusal.UnknownRecordedDecision);

        return await ReadHistoryAsync(scope, query, cancellationToken);
    }

    public async Task<string> GetWhyBeforeAsync(long changeId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<long> readable = Readable(scope).Select(decision => decision.Id);
        string? whyBefore = await db.RecordedDecisionChanges.Where(change => change.Id == changeId && change.FromWhy != null && readable.Contains(change.DecisionId))
                                .Select(change => change.FromWhy).SingleOrDefaultAsync(cancellationToken)
                            ?? throw new RefusedException(Refusal.UnknownRecordedDecision);
        return await richText.RenderAsync(whyBefore, cancellationToken);
    }

    public async Task<IReadOnlyList<RecordedDecisionSummary>> GetForTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        await tasks.RequireReadAsync(taskId, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<RecordedDecision> linked = await Readable(scope).AsNoTracking()
            .Include(decision => decision.Deciders).ThenInclude(decider => decider.Person)
            .Include(decision => decision.WithdrawnBy)
            .Where(decision => decision.Tasks.Any(link => link.TaskId == taskId))
            .OrderBy(decision => decision.WithdrawnAt != null).ThenByDescending(decision => decision.ListedAt).ThenByDescending(decision => decision.Id)
            .ToListAsync(cancellationToken);
        return linked.Select(RecordedDecisionSummary.From).ToList();
    }

    public async Task<long> RecordAsync(RecordDecisionForm form, CancellationToken cancellationToken)
    {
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
            db.RecordedDecisions.Add(recorded);
            history.Record(recorded, RecordedDecisionChangeKind.Recorded);
            activity.Record(form.ProjectId, new ProjectActivityChange(ProjectActivityKind.DecisionRecorded) { ToLabelOrName = recorded.What });
            RecordLinked(recorded, recorded.Tasks.Select(link => link.TaskId));
            await notices.ProduceRecordedDecisionMentionsAsync(recorded, string.Empty, cancellationToken);
        }, cancellationToken);
        return recorded.Id;
    }

    public async Task EditAsync(RecordedDecisionEditForm form, CancellationToken cancellationToken)
    {
        Content content = await CheckAsync(form, cancellationToken);
        await ChangeAsync(form.RecordedDecisionId, async decision =>
        {
            List<long> deciderIds = await RequireDecidersAsync(form.DeciderIds, decision.Deciders.Select(decider => decider.PersonId).ToList(), cancellationToken);
            List<long> taskIds = [.. await RequireReadableTasksAsync(form.TaskIds, cancellationToken), .. await UnreadableLinksAsync(decision, cancellationToken)];
            taskIds = taskIds.Distinct().ToList();
            if (taskIds.Count > RecordedDecisionContentBase.MAX_TASKS)
                throw new RefusedException(Refusal.TooManyRecordedDecisionLinks);

            List<long> linked = taskIds.Where(taskId => decision.Tasks.All(link => link.TaskId != taskId)).ToList();
            List<long> unlinked = decision.Tasks.Select(link => link.TaskId).Where(taskId => !taskIds.Contains(taskId)).ToList();
            if (decision.What == content.What && decision.Why == content.Why.Value && decision.DecidedOn == form.DecidedOn && linked.Count == 0 && unlinked.Count == 0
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
            await notices.ProduceRecordedDecisionMentionsAsync(decision, previous, cancellationToken);
        }, cancellationToken);
    }

    public Task WithdrawAsync(long recordedDecisionId, CancellationToken cancellationToken) =>
        ChangeAsync(recordedDecisionId, decision =>
        {
            if (decision.IsWithdrawn)
                return Task.CompletedTask;

            RecordedDecisionChange withdrawn = history.Record(decision, RecordedDecisionChangeKind.Withdrawn);
            decision.WithdrawnAt = withdrawn.At;
            decision.WithdrawnById = withdrawn.ActorId;
            activity.Record(decision.ProjectId, new ProjectActivityChange(ProjectActivityKind.DecisionWithdrawn) { ToLabelOrName = decision.What });
            return Task.CompletedTask;
        }, cancellationToken);

    public Task ReinstateAsync(long recordedDecisionId, CancellationToken cancellationToken) =>
        ChangeAsync(recordedDecisionId, decision =>
        {
            if (!decision.IsWithdrawn)
                return Task.CompletedTask;

            history.Record(decision, RecordedDecisionChangeKind.Reinstated);
            decision.WithdrawnAt = null;
            decision.WithdrawnById = null;
            activity.Record(decision.ProjectId, new ProjectActivityChange(ProjectActivityKind.DecisionReinstated) { ToLabelOrName = decision.What });
            return Task.CompletedTask;
        }, cancellationToken);

    /// <summary>Tells the activity of each of <paramref name="taskIds" /> that <paramref name="decision" /> now links it.</summary>
    private void RecordLinked(RecordedDecision decision, IEnumerable<long> taskIds) =>
        taskActivity.RecordAll(taskIds, new ActivityChange(ActivityKind.RecordedDecisionLinked, To: decision.What, TargetId: decision.ProjectId));

    /// <summary>The Recorded decisions on projects the <paramref name="scope" /> may read.</summary>
    private IQueryable<RecordedDecision> Readable(ReadScope scope)
    {
        IQueryable<long> readable = db.Projects.Where(scope.Projects).Select(project => project.Id);
        return db.RecordedDecisions.Where(decision => readable.Contains(decision.ProjectId));
    }

    /// <summary>Runs <paramref name="decide" /> on the decision with <paramref name="recordedDecisionId" />, read with its deciders and links, once the caller may change its project.</summary>
    private async Task ChangeAsync(long recordedDecisionId, Func<RecordedDecision, Task> decide, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        long projectId = await Readable(scope).Where(decision => decision.Id == recordedDecisionId).Select(decision => (long?)decision.ProjectId).SingleOrDefaultAsync(cancellationToken)
                         ?? throw new RefusedException(Refusal.UnknownRecordedDecision);
        await changes.ChangeProjectAsync(projectId, async () =>
        {
            RecordedDecision decision = await db.RecordedDecisions
                                            .Include(item => item.Deciders).ThenInclude(decider => decider.Person)
                                            .Include(item => item.Tasks)
                                            .SingleOrDefaultAsync(item => item.Id == recordedDecisionId, cancellationToken)
                                        ?? throw new RefusedException(Refusal.UnknownRecordedDecision);
            await decide(decision);
        }, cancellationToken);
    }

    /// <summary>What <paramref name="form" /> says, once its rules, counts and date pass.</summary>
    private async Task<Content> CheckAsync(RecordedDecisionContentBase form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (form.DeciderIds.Distinct().Count() > RecordedDecisionContentBase.MAX_DECIDERS || form.TaskIds.Distinct().Count() > RecordedDecisionContentBase.MAX_TASKS)
            throw new RefusedException(Refusal.TooManyRecordedDecisionLinks);

        StoredText why = TextLimit.OF_RECORDED_DECISION_WHY.Store(form.Why, markdownText);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        if (form.DecidedOn > calendar.Today)
            throw new RefusedException(Refusal.DecidedOnInFuture);

        return new Content(form.What.Trim(), why, calendar);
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

    /// <summary>The ids of the tasks <paramref name="decision" /> links that the caller may not read, which an edit keeps.</summary>
    private async Task<List<long>> UnreadableLinksAsync(RecordedDecision decision, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        long[] linkedIds = decision.Tasks.Select(link => link.TaskId).ToArray();
        List<long> readable = await db.Tasks.Where(scope.Tasks).Where(task => linkedIds.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken);
        return linkedIds.Except(readable).ToList();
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
        Dictionary<long, RecordedDecisionTaskView> readable = await db.Tasks.AsNoTracking().Where(scope.Tasks).Where(task => taskIds.Contains(task.Id))
            .ToDictionaryAsync(task => task.Id, RecordedDecisionTaskView.From, cancellationToken);
        return new RecordedDecisionHistory(
            page.Take(RecordedDecisionHistory.PAGE_SIZE).Select(change => RecordedDecisionChangeView.From(change, taskId => readable.GetValueOrDefault(taskId) ?? RecordedDecisionTaskView.Private)).ToList(),
            page.Count > RecordedDecisionHistory.PAGE_SIZE);
    }

    /// <summary>What a form says, ready to store, with the calendar it is stored by.</summary>
    private readonly record struct Content(string What, StoredText Why, WorkingCalendar Calendar);
}
