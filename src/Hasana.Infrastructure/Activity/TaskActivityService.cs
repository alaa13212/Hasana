using Hasana.Application.Activity;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.People;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Activity;

internal sealed class TaskActivityService(HasanaDbContext db, ITaskAccess tasks, IVisibility visibility, ICurrentSession session) : ITaskActivityService
{
    private const int MAX_AGENT_ACTIONS = 100;

    private static readonly ActivityKind[] PROJECT_KINDS = [ActivityKind.HomeAdded, ActivityKind.HomeRemoved, ActivityKind.HomeMoved];
    private static readonly ActivityKind[] FIELD_KINDS = [ActivityKind.FieldSet, ActivityKind.FieldCleared];
    private static readonly ActivityKind[] TAG_KINDS = [ActivityKind.TagAdded, ActivityKind.TagRemoved];
    private static readonly ActivityKind[] MERGE_KINDS = [ActivityKind.MergedInto, ActivityKind.MergedFrom];

    public async Task<IReadOnlyList<ActivityView>> GetActivityAsync(long taskId, CancellationToken cancellationToken)
    {
        await tasks.RequireReadAsync(taskId, cancellationToken);
        List<TaskActivity> entries = await db.TaskActivities.AsNoTracking().Include(activity => activity.Actor)
            .Where(activity => activity.TaskId == taskId)
            .OrderByDescending(activity => activity.At).ThenByDescending(activity => activity.Id)
            .ToListAsync(cancellationToken);
        return await ViewsOfAsync(taskId, entries, cancellationToken);
    }

    public async Task<IReadOnlyList<AgentActionView>> GetByAgentsAsync(AgentActivityQuery query, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        long personId = query.PersonId ?? me;
        if (personId != me && !await db.People.AnyAsync(person => person.Id == me && person.IsWorkspaceAdmin, cancellationToken))
            throw new RefusedException(Refusal.NotWorkspaceAdmin);

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        DateTimeOffset since = query.Since ?? DateTimeOffset.MinValue;
        IQueryable<long> readable = db.Tasks.Where(scope.Tasks).Select(task => task.Id);
        List<TaskActivity> entries = await db.TaskActivities.AsNoTracking().Include(activity => activity.Actor)
            .Where(activity => activity.ActorId == personId && activity.IsByAgent && activity.At >= since && readable.Contains(activity.TaskId))
            .OrderByDescending(activity => activity.At).ThenByDescending(activity => activity.Id).Take(MAX_AGENT_ACTIONS)
            .ToListAsync(cancellationToken);
        List<Comment> comments = await db.Comments.AsNoTracking().Include(comment => comment.Author)
            .Where(comment => comment.AuthorId == personId && comment.IsByAgent && comment.CreatedAt >= since && comment.DeletedAt == null && readable.Contains(comment.TaskId))
            .OrderByDescending(comment => comment.CreatedAt).ThenByDescending(comment => comment.Id).Take(MAX_AGENT_ACTIONS)
            .ToListAsync(cancellationToken);
        long[] taskIds = entries.Select(entry => entry.TaskId).Concat(comments.Select(comment => comment.TaskId)).Distinct().ToArray();
        Dictionary<long, TaskPage> pages = (await db.ReadTaskPagesAsync(scope, taskIds, cancellationToken)).ToDictionary(task => task.Id);

        List<AgentActionView> actions = comments.Select(comment => new AgentActionView(comment.TaskId, pages[comment.TaskId].Name, pages[comment.TaskId].PageProjectId,
            PersonSummary.Of(comment.Author, true), comment.CreatedAt)).ToList();
        foreach (IGrouping<long, TaskActivity> onTask in entries.GroupBy(entry => entry.TaskId))
        {
            TaskPage page = pages[onTask.Key];
            IReadOnlyList<ActivityView> views = await ViewsOfAsync(onTask.Key, onTask.ToList(), cancellationToken);
            actions.AddRange(views.Select(view => new AgentActionView(onTask.Key, page.Name, page.PageProjectId, view.Actor, view.At, view)));
        }

        return actions.OrderByDescending(action => action.At).Take(MAX_AGENT_ACTIONS).ToList();
    }

    /// <summary>The entries of one task as the caller may see them.</summary>
    private async Task<IReadOnlyList<ActivityView>> ViewsOfAsync(long taskId, List<TaskActivity> entries, CancellationToken cancellationToken)
    {
        entries = await WithoutUnreadableProjectsAsync(entries, cancellationToken);
        entries = await WithoutUnreadableFieldsAsync(entries, cancellationToken);
        entries = await WithoutHiddenTagsAsync(taskId, entries, cancellationToken);
        await HideUnreadableDuplicatesAsync(entries, cancellationToken);
        long[] targetIds = entries.Where(entry => entry.Kind == ActivityKind.Assigned).Select(entry => entry.TargetId!.Value).Distinct().ToArray();
        Dictionary<long, Person> targets = await db.People.AsNoTracking().Where(person => targetIds.Contains(person.Id)).ToDictionaryAsync(person => person.Id, cancellationToken);
        return entries.Select(entry => new ActivityView(PersonSummary.Of(entry.Actor, entry.IsByAgent), entry.At, entry.Kind, entry.From, entry.To,
            entry.Kind == ActivityKind.Assigned ? PersonSummary.From(targets[entry.TargetId!.Value]) : null)).ToList();
    }

    /// <summary>Takes the name of a merged task the caller may not read out of the merges that name it.</summary>
    private async Task HideUnreadableDuplicatesAsync(List<TaskActivity> entries, CancellationToken cancellationToken)
    {
        long[] otherIds = entries.Where(entry => MERGE_KINDS.Contains(entry.Kind)).Select(entry => entry.TargetId!.Value).Distinct().ToArray();
        if (otherIds.Length == 0)
            return;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        HashSet<long> readable = (await db.Tasks.Where(scope.Tasks).Where(task => otherIds.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
        foreach (TaskActivity entry in entries.Where(entry => MERGE_KINDS.Contains(entry.Kind) && !readable.Contains(entry.TargetId!.Value)))
            entry.To = null;
    }

    /// <summary>Leaves out the changes of fields whose project the caller may not read.</summary>
    private async Task<List<TaskActivity>> WithoutUnreadableFieldsAsync(List<TaskActivity> entries, CancellationToken cancellationToken)
    {
        long[] fieldIds = entries.Where(entry => FIELD_KINDS.Contains(entry.Kind)).Select(entry => entry.TargetId!.Value).Distinct().ToArray();
        if (fieldIds.Length == 0)
            return entries;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<long> readableProjects = db.Projects.Where(scope.Projects).Select(project => project.Id);
        HashSet<long> readableFields = (await db.CustomFields.Where(field => fieldIds.Contains(field.Id) && readableProjects.Contains(field.ProjectId))
            .Select(field => field.Id).ToListAsync(cancellationToken)).ToHashSet();
        return entries.Where(entry => !FIELD_KINDS.Contains(entry.Kind) || readableFields.Contains(entry.TargetId!.Value)).ToList();
    }

    /// <summary>Leaves out the changes of tags that no home of the task the caller may read lists.</summary>
    private async Task<List<TaskActivity>> WithoutHiddenTagsAsync(long taskId, List<TaskActivity> entries, CancellationToken cancellationToken)
    {
        if (!entries.Any(entry => TAG_KINDS.Contains(entry.Kind)))
            return entries;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<long> readableProjects = db.Projects.Where(scope.Projects).Select(project => project.Id);
        List<long> homes = await db.HomesOf(taskId).Where(home => readableProjects.Contains(home.ProjectId))
            .Select(home => home.ProjectId).ToListAsync(cancellationToken);
        HashSet<long> shown = (await db.TagsListedBy(homes).Select(tag => tag.Id).ToListAsync(cancellationToken)).ToHashSet();
        return entries.Where(entry => !TAG_KINDS.Contains(entry.Kind) || shown.Contains(entry.TargetId!.Value)).ToList();
    }

    private async Task<List<TaskActivity>> WithoutUnreadableProjectsAsync(List<TaskActivity> entries, CancellationToken cancellationToken)
    {
        long[] projectIds = entries.Where(entry => PROJECT_KINDS.Contains(entry.Kind)).Select(entry => entry.TargetId!.Value).Distinct().ToArray();
        if (projectIds.Length == 0)
            return entries;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        HashSet<long> readable = (await db.Projects.AsNoTracking().Where(scope.Projects).Where(project => projectIds.Contains(project.Id)).Select(project => project.Id).ToListAsync(cancellationToken)).ToHashSet();
        return entries.Where(entry => !PROJECT_KINDS.Contains(entry.Kind) || readable.Contains(entry.TargetId!.Value)).ToList();
    }
}
