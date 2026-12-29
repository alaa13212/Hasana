using Hasana.Application.Activity;
using Hasana.Application.Extensions;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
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
    private const int MAX_AGENT_ACTIONS = 100;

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

    public async Task<IReadOnlyList<AgentActionView>> GetByAgentsAsync(AgentActivityQuery query, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        long personId = query.PersonId ?? me;
        if (personId != me && !await currentPerson.IsWorkspaceAdminAsync(cancellationToken))
            throw new RefusedException(Refusal.NotWorkspaceAdmin);

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        DateTimeOffset since = query.Since ?? DateTimeOffset.MinValue;
        IQueryable<long> readable = db.Tasks.Where(scope.Tasks).Select(task => task.Id);
        List<TaskActivity> entries = await db.TaskActivities.AsNoTracking().Include(activity => activity.Actor)
            .Where(activity => activity.ActorId == personId && activity.ActorKind == ActorKind.Agent && activity.At >= since && readable.Contains(activity.TaskId))
            .VisibleTo(db, scope)
            .OrderByDescending(activity => activity.At).ThenByDescending(activity => activity.Id).Take(MAX_AGENT_ACTIONS)
            .ToListAsync(cancellationToken);
        List<Comment> comments = await db.Comments.AsNoTracking().Include(comment => comment.Author)
            .Where(comment => comment.AuthorId == personId && comment.AuthorKind == ActorKind.Agent && comment.CreatedAt >= since && comment.DeletedAt == null && readable.Contains(comment.TaskId))
            .OrderByDescending(comment => comment.CreatedAt).ThenByDescending(comment => comment.Id).Take(MAX_AGENT_ACTIONS)
            .ToListAsync(cancellationToken);
        List<ReviewVerdict> verdicts = await db.ReviewVerdicts.AsNoTracking().Include(verdict => verdict.Reviewer).Include(verdict => verdict.Round.Deliverable.Review)
            .Where(verdict => verdict.ReviewerId == personId && verdict.IsByAgent && verdict.At >= since && readable.Contains(verdict.Round.Deliverable.Review.TaskId))
            .OrderByDescending(verdict => verdict.At).ThenByDescending(verdict => verdict.Id).Take(MAX_AGENT_ACTIONS)
            .ToListAsync(cancellationToken);
        List<DecisionRound> decisions = await db.DecisionRounds.AsNoTracking().Include(round => round.Decider).Include(round => round.Request)
            .Where(round => round.DeciderId == personId && round.IsAnsweredByAgent && round.DecidedAt >= since && readable.Contains(round.Request.TaskId))
            .OrderByDescending(round => round.DecidedAt).ThenByDescending(round => round.Id).Take(MAX_AGENT_ACTIONS)
            .ToListAsync(cancellationToken);
        long[] taskIds = entries.Select(entry => entry.TaskId).Concat(comments.Select(comment => comment.TaskId))
            .Concat(verdicts.Select(verdict => verdict.Round.Deliverable.Review.TaskId)).Concat(decisions.Select(round => round.Request.TaskId)).Distinct().ToArray();
        Dictionary<long, AgentActionTask> acted = (await db.ReadTaskPagesAsync(scope, taskIds, cancellationToken))
            .ToDictionary(page => page.Id, page => new AgentActionTask(page.Id, page.Name, page.PageProjectId));

        List<AgentActionView> actions = comments.Select(comment => AgentActionView.From(acted[comment.TaskId], comment)).ToList();
        actions.AddRange(verdicts.Select(verdict => AgentActionView.From(acted[verdict.Round.Deliverable.Review.TaskId], verdict)));
        actions.AddRange(decisions.Select(round => AgentActionView.From(acted[round.Request.TaskId], round)));
        IReadOnlyDictionary<long, ActivityView> views = await ViewsOfAsync(entries, scope, cancellationToken);
        actions.AddRange(entries.Select(entry => AgentActionView.From(acted[entry.TaskId], views[entry.Id])));
        return actions.OrderByDescending(action => action.At).Take(MAX_AGENT_ACTIONS).ToList();
    }

    public async Task<DescriptionDiff> GetDescriptionChangesAsync(long taskId, long revisionId, CancellationToken cancellationToken)
    {
        await tasks.RequireReadAsync(taskId, cancellationToken);
        DescriptionRevision revision = await db.DescriptionRevisions.AsNoTracking()
                                           .FirstOrDefaultAsync(item => item.Id == revisionId && item.Activity.TaskId == taskId, cancellationToken)
                                       ?? throw new RefusedException(Refusal.UnknownDescriptionChange);
        return await DescriptionDiffer.ChangesOfAsync(revision, richText, cancellationToken);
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
}
