using Hasana.Application.Activity;
using Hasana.Application.Extensions;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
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

    public Task<IReadOnlyList<ActivityView>> GetActivityAsync(long taskId, CancellationToken cancellationToken) => reads.ReadTogetherAsync(async () =>
    {
        await tasks.RequireReadAsync(taskId, cancellationToken);
        List<TaskActivity> entries = await db.TaskActivities.AsNoTracking().Include(activity => activity.Actor).Include(activity => activity.Rule).Include(activity => activity.SetOffBy)
            .Where(activity => activity.TaskId == taskId)
            .OrderByDescending(activity => activity.At).ThenByDescending(activity => activity.Id)
            .ToListAsync(cancellationToken);
        if (entries.Count == 0)
            return [];

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await ViewsOfAsync(new ActivityBatch(taskId, entries, scope), cancellationToken);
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
            .OrderByDescending(activity => activity.At).ThenByDescending(activity => activity.Id).Take(MAX_AGENT_ACTIONS)
            .ToListAsync(cancellationToken);
        List<Comment> comments = await db.Comments.AsNoTracking().Include(comment => comment.Author)
            .Where(comment => comment.AuthorId == personId && comment.AuthorKind == ActorKind.Agent && comment.CreatedAt >= since && comment.DeletedAt == null && readable.Contains(comment.TaskId))
            .OrderByDescending(comment => comment.CreatedAt).ThenByDescending(comment => comment.Id).Take(MAX_AGENT_ACTIONS)
            .ToListAsync(cancellationToken);
        long[] taskIds = entries.Select(entry => entry.TaskId).Concat(comments.Select(comment => comment.TaskId)).Distinct().ToArray();
        Dictionary<long, AgentActionTask> acted = (await db.ReadTaskPagesAsync(scope, taskIds, cancellationToken))
            .ToDictionary(page => page.Id, page => new AgentActionTask(page.Id, page.Name, page.PageProjectId));

        List<AgentActionView> actions = comments.Select(comment => AgentActionView.From(acted[comment.TaskId], comment)).ToList();
        foreach (IGrouping<long, TaskActivity> onTask in entries.GroupBy(entry => entry.TaskId))
        {
            IReadOnlyList<ActivityView> views = await ViewsOfAsync(new ActivityBatch(onTask.Key, onTask.ToList(), scope), cancellationToken);
            actions.AddRange(views.Select(view => AgentActionView.From(acted[onTask.Key], view)));
        }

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

    /// <summary>The entries of one task as the caller may see them.</summary>
    private async Task<IReadOnlyList<ActivityView>> ViewsOfAsync(ActivityBatch batch, CancellationToken cancellationToken)
    {
        List<TaskActivity> visible = await FilterVisibleAsync(batch, cancellationToken);
        long[] targetIds = TargetIds(visible.Where(entry => entry.Kind.Target() == ActivityTarget.Person && entry.TargetId.HasValue));
        Dictionary<long, Person> targets = targetIds.Length == 0
            ? []
            : await db.People.AsNoTracking().Where(person => targetIds.Contains(person.Id)).ToDictionaryAsync(person => person.Id, cancellationToken);
        long[] described = visible.Where(entry => entry.Kind == ActivityKind.DescriptionChanged).Select(entry => entry.Id).ToArray();
        Dictionary<long, long> revisions = described.Length == 0
            ? []
            : await db.DescriptionRevisions.AsNoTracking().Where(revision => described.Contains(revision.ActivityId)).ToDictionaryAsync(revision => revision.ActivityId, revision => revision.Id, cancellationToken);
        HashSet<long> opened = await OpenEntryIdsAsync(batch with { Entries = visible }, cancellationToken);
        IReadOnlySet<long> rules = await db.ReadKnownRulesAsync(batch.Scope, visible.Select(entry => entry.RuleId), cancellationToken);
        return visible.Select(entry => ActivityView.Of(entry, new ActivityReadout(
            entry.Kind.Target() == ActivityTarget.Person && entry.TargetId.HasValue ? targets[entry.TargetId.Value] : null,
            revisions.TryGetValue(entry.Id, out long revisionId) ? revisionId : null,
            entry.RuleId is { } ruleId && rules.Contains(ruleId),
            opened.Contains(entry.Id)))).ToList();
    }

    /// <summary>Filters and redacts activity entries according to each kind's declared target.</summary>
    private async Task<List<TaskActivity>> FilterVisibleAsync(ActivityBatch batch, CancellationToken cancellationToken)
    {
        ILookup<ActivityTarget, TaskActivity> byTarget = batch.Entries.ToLookup(entry => entry.Kind.Target());
        HashSet<long> readableProjects = await ReadableProjectIdsAsync(byTarget[ActivityTarget.Project], batch.Scope, cancellationToken);
        HashSet<long> readableFields = await ReadableFieldIdsAsync(byTarget[ActivityTarget.CustomField], batch.Scope, cancellationToken);
        HashSet<long> shownTags = byTarget[ActivityTarget.Tag].Any()
            ? await ShownTagIdsAsync(batch.TaskId, batch.Scope, cancellationToken)
            : [];
        HashSet<long> readableTasks = await ReadableTaskIdsAsync(byTarget[ActivityTarget.RelatedTask].Concat(byTarget[ActivityTarget.ReasonTask]), batch.Scope, cancellationToken);
        HashSet<long> shownSubtasks = await ShownSubtaskIdsAsync(byTarget[ActivityTarget.Subtask].ToList(), batch, cancellationToken);
        HashSet<long> readableForms = await ReadableFormIdsAsync(byTarget[ActivityTarget.Form], batch.Scope, cancellationToken);
        long readerId = session.RequirePersonId();

        List<TaskActivity> visible = new(batch.Entries.Count);
        foreach (TaskActivity entry in batch.Entries)
        {
            switch (entry.Kind.Target())
            {
                case ActivityTarget.Task:
                case ActivityTarget.Person:
                case ActivityTarget.Team:
                    visible.Add(entry);
                    break;
                case ActivityTarget.Project:
                    if (readableProjects.Contains(entry.TargetId!.Value))
                        visible.Add(entry);
                    break;
                case ActivityTarget.CustomField:
                    if (readableFields.Contains(entry.TargetId!.Value))
                        visible.Add(entry);
                    break;
                case ActivityTarget.Tag:
                    if (shownTags.Contains(entry.TargetId!.Value))
                        visible.Add(entry);
                    break;
                case ActivityTarget.RelatedTask:
                    if (!readableTasks.Contains(entry.TargetId!.Value))
                        entry.To = null;
                    visible.Add(entry);
                    break;
                case ActivityTarget.Subtask:
                    if (shownSubtasks.Contains(entry.TargetId!.Value))
                        visible.Add(entry);
                    break;
                case ActivityTarget.ReasonTask:
                    if (!readableTasks.Contains(entry.TargetId!.Value))
                        entry.Reason = null;
                    visible.Add(entry);
                    break;
                case ActivityTarget.Form:
                    if (entry.ActorId != readerId && !readableForms.Contains(entry.TargetId!.Value))
                        entry.To = null;
                    visible.Add(entry);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(entry.Kind), entry.Kind, $"Unsupported activity target for {entry.Kind}.");
            }
        }

        return visible;
    }

    /// <summary>The ids of those entries that name a team, a project or another task whose page the caller may open.</summary>
    private async Task<HashSet<long>> OpenEntryIdsAsync(ActivityBatch batch, CancellationToken cancellationToken)
    {
        ILookup<ActivityTarget, TaskActivity> byTarget = batch.Entries.Where(entry => entry.TargetId.HasValue).ToLookup(entry => entry.Kind.Target());
        List<TaskActivity> tasksNamed = byTarget[ActivityTarget.RelatedTask].Concat(byTarget[ActivityTarget.Subtask]).ToList();
        HashSet<long> readableTasks = await ReadableTaskIdsAsync(tasksNamed, batch.Scope, cancellationToken);
        long[] teamIds = TargetIds(byTarget[ActivityTarget.Team]);
        HashSet<long> standingTeams = teamIds.Length == 0 ? [] : (await db.Teams.Where(team => teamIds.Contains(team.Id)).Select(team => team.Id).ToListAsync(cancellationToken)).ToHashSet();
        return tasksNamed.Where(entry => readableTasks.Contains(entry.TargetId!.Value))
            .Concat(byTarget[ActivityTarget.Team].Where(entry => standingTeams.Contains(entry.TargetId!.Value)))
            .Concat(byTarget[ActivityTarget.Project])
            .Select(entry => entry.Id).ToHashSet();
    }

    private static long[] TargetIds(IEnumerable<TaskActivity> entries) =>
        entries.Select(entry => entry.TargetId!.Value).Distinct().ToArray();

    private async Task<HashSet<long>> ReadableProjectIdsAsync(IEnumerable<TaskActivity> entries, ReadScope scope, CancellationToken cancellationToken)
    {
        long[] projectIds = TargetIds(entries);
        if (projectIds.Length == 0)
            return [];

        return (await db.Projects.AsNoTracking().Where(scope.Projects).Where(project => projectIds.Contains(project.Id))
            .Select(project => project.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    private async Task<HashSet<long>> ReadableFieldIdsAsync(IEnumerable<TaskActivity> entries, ReadScope scope, CancellationToken cancellationToken)
    {
        long[] fieldIds = TargetIds(entries);
        if (fieldIds.Length == 0)
            return [];

        IQueryable<long> readableProjects = db.Projects.Where(scope.Projects).Select(project => project.Id);
        return (await db.CustomFields.Where(field => fieldIds.Contains(field.Id) && readableProjects.Contains(field.ProjectId))
            .Select(field => field.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    private async Task<HashSet<long>> ReadableFormIdsAsync(IEnumerable<TaskActivity> entries, ReadScope scope, CancellationToken cancellationToken)
    {
        long[] formIds = TargetIds(entries);
        if (formIds.Length == 0)
            return [];

        IQueryable<long> readableProjects = db.Projects.Where(scope.Projects).Select(project => project.Id);
        return (await db.Forms.IgnoreQueryFilters().Where(form => formIds.Contains(form.Id) && form.Project.DeletedAt == null && readableProjects.Contains(form.ProjectId))
            .Select(form => form.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    private async Task<HashSet<long>> ShownTagIdsAsync(long taskId, ReadScope scope, CancellationToken cancellationToken)
    {
        List<long> homes = await db.ReadableHomeIdsOf(scope, taskId).ToListAsync(cancellationToken);
        return (await db.TagsListedBy(homes).Select(tag => tag.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    private async Task<HashSet<long>> ReadableTaskIdsAsync(IEnumerable<TaskActivity> entries, ReadScope scope, CancellationToken cancellationToken)
    {
        long[] taskIds = TargetIds(entries);
        if (taskIds.Length == 0)
            return [];

        return (await db.Tasks.Where(scope.Tasks).Where(task => taskIds.Contains(task.Id))
            .Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    /// <summary>The subtasks the entries name to the caller: every one, deleted ones too, when they read the task in another way than by following below it, else those they may read now.</summary>
    private async Task<HashSet<long>> ShownSubtaskIdsAsync(IReadOnlyCollection<TaskActivity> entries, ActivityBatch batch, CancellationToken cancellationToken)
    {
        long[] subtaskIds = TargetIds(entries);
        if (subtaskIds.Length == 0)
            return [];

        bool isReadInOwnRight = await db.Tasks.Where(batch.Scope.Tasks).Where(batch.Scope.TasksOnlyFromBelow.Not()).AnyAsync(task => task.Id == batch.TaskId, cancellationToken);
        return isReadInOwnRight ? subtaskIds.ToHashSet() : await ReadableTaskIdsAsync(entries, batch.Scope, cancellationToken);
    }

    private readonly record struct ActivityBatch(long TaskId, List<TaskActivity> Entries, ReadScope Scope);
}
