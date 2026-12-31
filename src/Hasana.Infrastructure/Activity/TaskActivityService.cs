using Hasana.Application.Activity;
using Hasana.Application.Extensions;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Activity;

internal sealed class TaskActivityService(HasanaDbContext db, ITaskAccess tasks, IVisibility visibility, ICurrentSession session, ICurrentPerson currentPerson, IRichText richText, ISharedReads reads) : ITaskActivityService
{
    /// <summary>How many characters of a comment the list of agents' actions shows at most.</summary>
    private const int COMMENT_START_LENGTH = 150;

    public Task<LatestTaskActivity<ActivityView>> GetLatestActivityAsync(long taskId, CancellationToken cancellationToken) => reads.ReadTogetherAsync(async () =>
    {
        await tasks.RequireReadAsync(taskId, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        LatestTaskActivity<TaskActivity> latest = new(await ReadLatestAsync(FeedMode.Comments), await ReadLatestAsync(FeedMode.Reviews), await ReadLatestAsync(FeedMode.All));
        IReadOnlyDictionary<long, ActivityView> views = await ViewsOfAsync(latest.Each(), scope, cancellationToken);
        return latest.As(entry => views[entry.Id]);

        Task<ActivityPage<TaskActivity>> ReadLatestAsync(FeedMode mode) => ReadEntriesAsync(new TaskActivityQuery { ItemId = taskId, Mode = mode }, scope, cancellationToken);
    });

    public Task<ActivityPage<ActivityView>> GetActivityAsync(TaskActivityQuery query, CancellationToken cancellationToken) => reads.ReadTogetherAsync(async () =>
    {
        await tasks.RequireReadAsync(query.ItemId, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        ActivityPage<TaskActivity> page = await ReadEntriesAsync(query, scope, cancellationToken);
        IReadOnlyDictionary<long, ActivityView> views = await ViewsOfAsync(page.Items, scope, cancellationToken);
        return page.As(entry => views[entry.Id]);
    });

    public async Task<ActivityPage<AgentActionView>> GetByAgentsAsync(AgentActivityQuery query, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        long personId = query.PersonId ?? me;
        if (personId != me && !await currentPerson.IsWorkspaceAdminAsync(cancellationToken))
            throw new RefusedException(Refusal.NotWorkspaceAdmin);

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        DateTimeOffset since = (query.Since ?? DateTimeOffset.MinValue).ToUniversalTime();
        IQueryable<AgentAction> actions = AgentActions(personId, scope).Where(action => action.At >= since);
        if (query.Before is { } before)
        {
            DateTimeOffset at = before.At.ToUniversalTime();
            actions = actions.Where(action => action.At < at || (action.At == at && (action.Kind > before.Kind || (action.Kind == before.Kind && action.EntryId < before.EntryId))));
        }

        List<AgentAction> read = await actions.OrderByDescending(action => action.At).ThenBy(action => action.Kind).ThenByDescending(action => action.EntryId)
            .Take(AgentActivityQuery.PAGE_SIZE + 1).ToListAsync(cancellationToken);
        return new ActivityPage<AgentActionView>(await ViewsOfAsync(read.Take(AgentActivityQuery.PAGE_SIZE).ToList(), scope, cancellationToken), read.Count > AgentActivityQuery.PAGE_SIZE);
    }

    public async Task<DescriptionDiff> GetDescriptionChangesAsync(long taskId, long revisionId, CancellationToken cancellationToken)
    {
        await tasks.RequireReadAsync(taskId, cancellationToken);
        DescriptionRevision revision = await db.DescriptionRevisions.AsNoTracking()
                                           .FirstOrDefaultAsync(item => item.Id == revisionId && item.Activity.TaskId == taskId, cancellationToken)
                                       ?? throw new RefusedException(Refusal.UnknownDescriptionChange);
        return await DescriptionDiffer.ChangesOfAsync(revision, richText, cancellationToken);
    }

    /// <summary>Everything the agents of the person with <paramref name="personId" /> did that <paramref name="scope" /> may see.</summary>
    private IQueryable<AgentAction> AgentActions(long personId, ReadScope scope)
    {
        IQueryable<long> tasksRead = db.Tasks.Where(scope.Tasks).Select(task => task.Id);
        IQueryable<long> projectsRead = db.Projects.Where(scope.Projects).Select(project => project.Id);
        IQueryable<AgentAction> taskChanges = db.TaskActivities
            .Where(entry => entry.ActorId == personId && entry.ActorKind == ActorKind.Agent && tasksRead.Contains(entry.TaskId))
            .VisibleTo(db, scope)
            .Select(entry => new AgentAction { Kind = AgentActionKind.TaskChange, EntryId = entry.Id, At = entry.At });
        IQueryable<AgentAction> comments = db.Comments
            .Where(comment => comment.AuthorId == personId && comment.AuthorKind == ActorKind.Agent && comment.DeletedAt == null && tasksRead.Contains(comment.TaskId))
            .Select(comment => new AgentAction { Kind = AgentActionKind.Comment, EntryId = comment.Id, At = comment.CreatedAt });
        IQueryable<AgentAction> verdicts = db.ReviewVerdicts
            .Where(verdict => verdict.ReviewerId == personId && verdict.IsByAgent && tasksRead.Contains(verdict.Round.Deliverable.Review.TaskId))
            .Select(verdict => new AgentAction { Kind = AgentActionKind.Verdict, EntryId = verdict.Id, At = verdict.At });
        IQueryable<AgentAction> asked = db.ReviewRounds
            .Where(round => round.AuthorId == personId && round.IsByAgent && tasksRead.Contains(round.Deliverable.Review.TaskId))
            .Select(round => new AgentAction { Kind = AgentActionKind.ReviewRequest, EntryId = round.Id, At = round.SubmittedAt });
        IQueryable<AgentAction> decisions = db.DecisionRounds
            .Where(round => round.DeciderId == personId && round.IsAnsweredByAgent && round.DecidedAt != null && tasksRead.Contains(round.Request.TaskId))
            .Select(round => new AgentAction { Kind = AgentActionKind.DecisionAnswer, EntryId = round.Id, At = round.DecidedAt!.Value });
        IQueryable<AgentAction> projectChanges = db.ProjectActivities
            .Where(entry => entry.ActorId == personId && entry.ActorKind == ActorKind.Agent && projectsRead.Contains(entry.ProjectId))
            .Select(entry => new AgentAction { Kind = AgentActionKind.ProjectChange, EntryId = entry.Id, At = entry.At });
        return taskChanges.Concat(comments).Concat(verdicts).Concat(asked).Concat(decisions).Concat(projectChanges);
    }

    /// <summary>What <paramref name="actions" /> show, in their order, without those gone since they were read.</summary>
    private async Task<IReadOnlyList<AgentActionView>> ViewsOfAsync(IReadOnlyList<AgentAction> actions, ReadScope scope, CancellationToken cancellationToken)
    {
        long[] entryIds = IdsOf(AgentActionKind.TaskChange);
        long[] commentIds = IdsOf(AgentActionKind.Comment);
        long[] verdictIds = IdsOf(AgentActionKind.Verdict);
        long[] askedIds = IdsOf(AgentActionKind.ReviewRequest);
        long[] roundIds = IdsOf(AgentActionKind.DecisionAnswer);
        long[] changeIds = IdsOf(AgentActionKind.ProjectChange);
        List<TaskActivity> entries = entryIds.Length == 0 ? [] : await db.TaskActivities.AsNoTracking().Include(entry => entry.Actor).Where(entry => entryIds.Contains(entry.Id)).ToListAsync(cancellationToken);
        List<Comment> comments = commentIds.Length == 0
            ? []
            : await db.Comments.AsNoTracking().Include(comment => comment.Author).Include(comment => comment.Attachments).Where(comment => commentIds.Contains(comment.Id)).ToListAsync(cancellationToken);
        List<ReviewVerdict> verdicts = verdictIds.Length == 0
            ? []
            : await db.ReviewVerdicts.AsNoTracking().Include(verdict => verdict.Reviewer).Include(verdict => verdict.Round.Deliverable.Review).Where(verdict => verdictIds.Contains(verdict.Id)).ToListAsync(cancellationToken);
        List<ReviewRound> asked = askedIds.Length == 0
            ? []
            : await db.ReviewRounds.AsNoTracking().Include(round => round.Author).Include(round => round.Deliverable.Review).Where(round => askedIds.Contains(round.Id)).ToListAsync(cancellationToken);
        IReadOnlyDictionary<long, DeliverableHeading> headings = await db.ReadHeadingsAsync(asked.Select(round => round.DeliverableId).ToList(), cancellationToken);
        List<DecisionRound> rounds = roundIds.Length == 0
            ? []
            : await db.DecisionRounds.AsNoTracking().Include(round => round.Decider).Include(round => round.Request).Where(round => roundIds.Contains(round.Id)).ToListAsync(cancellationToken);
        List<ProjectActivity> changes = changeIds.Length == 0
            ? []
            : await db.ProjectActivities.AsNoTracking().IncludeNamed().Include(entry => entry.Project).Where(entry => changeIds.Contains(entry.Id)).ToListAsync(cancellationToken);
        long[] taskIds = entries.Select(entry => entry.TaskId).Concat(comments.Select(comment => comment.TaskId))
            .Concat(verdicts.Select(verdict => verdict.Round.Deliverable.Review.TaskId)).Concat(asked.Select(round => round.Deliverable.Review.TaskId)).Concat(rounds.Select(round => round.Request.TaskId)).Distinct().ToArray();
        Dictionary<long, AgentActionPlace> places = (await db.ReadTaskPagesAsync(scope, taskIds, cancellationToken))
            .ToDictionary(page => page.Id, page => new AgentActionPlace(page.Id, page.Name, page.PageProjectId, page.PageProjectName));
        IReadOnlyList<string> starts = await richText.ExcerptAsync(comments.Select(comment => new ExcerptSource(comment.Body, comment.Attachments.Select(file => file.Id).ToList())).ToList(), COMMENT_START_LENGTH, cancellationToken);
        IReadOnlyDictionary<long, ActivityView> taskViews = await ViewsOfAsync(entries, scope, cancellationToken);
        IReadOnlyDictionary<long, ProjectActivityView> projectViews = await db.ReadViewsAsync(changes, scope, cancellationToken);

        List<AgentActionView> views =
        [
            .. entries.Where(entry => places.ContainsKey(entry.TaskId)).Select(entry => AgentActionView.From(places[entry.TaskId], taskViews[entry.Id])),
            .. comments.Zip(starts).Where(written => places.ContainsKey(written.First.TaskId)).Select(written => AgentActionView.From(written.First, new AgentCommentReadout(places[written.First.TaskId], written.Second))),
            .. verdicts.Where(verdict => places.ContainsKey(verdict.Round.Deliverable.Review.TaskId)).Select(verdict => AgentActionView.From(places[verdict.Round.Deliverable.Review.TaskId], verdict)),
            .. asked.Where(round => places.ContainsKey(round.Deliverable.Review.TaskId) && headings.ContainsKey(round.DeliverableId)).Select(round => AgentActionView.From(round, new AgentReviewReadout(places[round.Deliverable.Review.TaskId], headings[round.DeliverableId]))),
            .. rounds.Where(round => places.ContainsKey(round.Request.TaskId)).Select(round => AgentActionView.From(places[round.Request.TaskId], round)),
            .. changes.Select(entry => AgentActionView.From(entry.Project, projectViews[entry.Id])),
        ];
        Dictionary<(AgentActionKind, long), AgentActionView> byEntry = views.ToDictionary(view => (view.Kind, view.EntryId));
        return actions.Select(action => byEntry.GetValueOrDefault((action.Kind, action.EntryId))).OfType<AgentActionView>().ToList();

        long[] IdsOf(AgentActionKind kind) => actions.Where(action => action.Kind == kind).Select(action => action.EntryId).ToArray();
    }

    /// <summary>The page of entries that <paramref name="query" /> asks for, of those that <paramref name="scope" /> may see.</summary>
    private Task<ActivityPage<TaskActivity>> ReadEntriesAsync(TaskActivityQuery query, ReadScope scope, CancellationToken cancellationToken) =>
        db.TaskActivities.AsNoTracking().Include(entry => entry.Actor).Include(entry => entry.Rule).Include(entry => entry.SetOffBy)
            .Where(entry => entry.TaskId == query.ItemId)
            .ShownIn(query.Mode)
            .VisibleTo(db, scope)
            .ReadPageAsync(query, ActivityQuery.PAGE_SIZE, cancellationToken);

    /// <summary>The views of entries that <paramref name="scope" /> may see, by their ids, each without the names of tasks and Forms it may not read.</summary>
    private async Task<IReadOnlyDictionary<long, ActivityView>> ViewsOfAsync(IReadOnlyCollection<TaskActivity> entries, ReadScope scope, CancellationToken cancellationToken)
    {
        ILookup<ActivityTarget, TaskActivity> byTarget = entries.Where(entry => entry.TargetId.HasValue).ToLookup(entry => entry.Kind.Target());
        HashSet<long> readableTasks = await ReadableTaskIdsAsync(byTarget[ActivityTarget.RelatedTask].Concat(byTarget[ActivityTarget.ReasonTask]).Concat(byTarget[ActivityTarget.Subtask]), scope, cancellationToken);
        HashSet<long> readableForms = await ReadableFormIdsAsync(byTarget[ActivityTarget.Form], scope, cancellationToken);
        long[] teamIds = TargetIds(byTarget[ActivityTarget.Team]);
        HashSet<long> standingTeams = teamIds.Length == 0 ? [] : (await db.Teams.Where(team => teamIds.Contains(team.Id)).Select(team => team.Id).ToListAsync(cancellationToken)).ToHashSet();
        long[] targetIds = TargetIds(byTarget[ActivityTarget.Person]);
        Dictionary<long, Person> targets = targetIds.Length == 0
            ? []
            : await db.People.AsNoTracking().Where(person => targetIds.Contains(person.Id)).ToDictionaryAsync(person => person.Id, cancellationToken);
        long[] described = entries.Where(entry => entry.Kind == ActivityKind.DescriptionChanged).Select(entry => entry.Id).ToArray();
        Dictionary<long, long> revisions = described.Length == 0
            ? []
            : await db.DescriptionRevisions.AsNoTracking().Where(revision => described.Contains(revision.ActivityId)).ToDictionaryAsync(revision => revision.ActivityId, revision => revision.Id, cancellationToken);
        IReadOnlySet<long> rules = await db.ReadKnownRulesAsync(scope, entries.Select(entry => entry.RuleId), cancellationToken);
        long readerId = session.RequirePersonId();
        foreach (TaskActivity entry in entries)
            Redact(entry);

        return entries.ToDictionary(entry => entry.Id, entry => ActivityView.Of(entry, new ActivityReadout(
            entry.Kind.Target() == ActivityTarget.Person && entry.TargetId is { } targetId ? targets[targetId] : null,
            revisions.TryGetValue(entry.Id, out long revisionId) ? revisionId : null,
            entry.RuleId is { } ruleId && rules.Contains(ruleId),
            IsOpen(entry))));

        void Redact(TaskActivity entry)
        {
            ActivityTarget target = entry.Kind.Target();
            if (target == ActivityTarget.RelatedTask && !readableTasks.Contains(entry.TargetId!.Value))
                entry.To = null;
            else if (target == ActivityTarget.ReasonTask && !readableTasks.Contains(entry.TargetId!.Value))
                entry.Reason = null;
            else if (target == ActivityTarget.Form && entry.ActorId != readerId && !readableForms.Contains(entry.TargetId!.Value))
                entry.To = null;
        }

        bool IsOpen(TaskActivity entry) => entry.TargetId is { } id && entry.Kind.Target() switch
        {
            ActivityTarget.RelatedTask or ActivityTarget.Subtask => readableTasks.Contains(id),
            ActivityTarget.Team => standingTeams.Contains(id),
            ActivityTarget.Project => true,
            _ => false,
        };
    }

    private static long[] TargetIds(IEnumerable<TaskActivity> entries) =>
        entries.Select(entry => entry.TargetId!.Value).Distinct().ToArray();

    private async Task<HashSet<long>> ReadableFormIdsAsync(IEnumerable<TaskActivity> entries, ReadScope scope, CancellationToken cancellationToken)
    {
        long[] formIds = TargetIds(entries);
        if (formIds.Length == 0)
            return [];

        IQueryable<long> readableProjects = db.Projects.Where(scope.Projects).Select(project => project.Id);
        return (await db.Forms.IgnoreQueryFilters().Where(form => formIds.Contains(form.Id) && form.Project.DeletedAt == null && readableProjects.Contains(form.ProjectId))
            .Select(form => form.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    private async Task<HashSet<long>> ReadableTaskIdsAsync(IEnumerable<TaskActivity> entries, ReadScope scope, CancellationToken cancellationToken)
    {
        long[] taskIds = TargetIds(entries);
        if (taskIds.Length == 0)
            return [];

        return (await db.Tasks.Where(scope.Tasks).Where(task => taskIds.Contains(task.Id))
            .Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    /// <summary>One thing an agent did and the row that records it.</summary>
    private sealed class AgentAction
    {
        public AgentActionKind Kind { get; init; }

        public long EntryId { get; init; }

        public DateTimeOffset At { get; init; }
    }
}
