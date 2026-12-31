using Hasana.Application.LiveUpdates;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Attachments;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Repeats;

/// <summary>Copies a task with its subtasks at every depth, and what each carries, into new rows of the open change.</summary>
internal sealed class TreeCopy(HasanaDbContext db, IWorkChanges changes, IActivityLog activity, CopyPlan plan)
{
    private readonly Dictionary<long, TaskItem> _copies = new();
    private readonly Dictionary<(long ProjectId, long? SectionId), int> _nextPlaces = new();

    /// <summary>The copies made so far, the task's first.</summary>
    public IEnumerable<TaskItem> Copies => _copies.Values;

    /// <summary>Adds the copies and everything they carry and answers the copy of the task, which has no Repeat yet.</summary>
    public async Task<TaskItem> MakeAsync(CancellationToken cancellationToken)
    {
        IQueryable<long> treeIds = TreeIds();
        List<TaskItem> originals = await db.Tasks.AsNoTracking().Where(task => treeIds.Contains(task.Id)).ToListAsync(cancellationToken);
        Dictionary<long, List<long>> above = (await db.TaskAncestors.AsNoTracking().Where(link => treeIds.Contains(link.TaskId)).ToListAsync(cancellationToken))
            .GroupBy(link => link.TaskId).ToDictionary(group => group.Key, group => group.Select(link => link.AncestorId).ToList());
        foreach (TaskItem original in originals.OrderBy(task => above.GetValueOrDefault(task.Id)?.Count ?? 0))
            _copies[original.Id] = Copy(original, above.GetValueOrDefault(original.Id) ?? []);

        await LeaveRetiredTeamsAsync(cancellationToken);
        await LandWithoutAssigneeAsync(cancellationToken);
        db.Tasks.AddRange(_copies.Values);
        await CopySectionsAsync(treeIds, cancellationToken);
        await CopyHomesAsync(treeIds, cancellationToken);
        await CarryAsync(db.TaskFieldValues.Where(value => treeIds.Contains(value.TaskId)), CopyOf);
        await CarryAsync(db.TaskTags.Where(tag => treeIds.Contains(tag.TaskId)), CopyOf);
        await CarryAsync(db.TaskFollowers.Where(follower => treeIds.Contains(follower.TaskId)), CopyOf);
        await CopyExpectedAsync(treeIds, cancellationToken);
        await CopyAttachmentsAsync(treeIds, cancellationToken);
        await RecordCreationsAsync(originals, cancellationToken);
        return _copies[plan.Task.Id];

        async Task CarryAsync<T>(IQueryable<T> rows, Func<T, TaskItem, T> copyOf) where T : class, ITaskScoped
        {
            foreach (T row in await rows.AsNoTracking().ToListAsync(cancellationToken))
                db.Add(copyOf(row, _copies[row.TaskId]));
        }
    }

    /// <summary>Gives each copy what is expected on its original, nothing of it delivered.</summary>
    private async Task CopyExpectedAsync(IQueryable<long> treeIds, CancellationToken cancellationToken)
    {
        List<ExpectedDeliverable> originals = await db.ExpectedDeliverables.AsNoTracking().Where(expected => treeIds.Contains(expected.TaskId)).OrderBy(expected => expected.Id).ToListAsync(cancellationToken);
        IReadOnlyDictionary<long, long> countingIds = await db.ReadCountingKindIdsAsync(originals.Select(expected => expected.KindId), await ReadOwningTeamIdAsync(cancellationToken), cancellationToken);
        db.ExpectedDeliverables.AddRange(originals.Select(expected => new ExpectedDeliverable { Task = _copies[expected.TaskId], Values = expected.Values.Renewed(countingIds) }));
    }

    /// <summary>The id of the team that owns the project of the task copied.</summary>
    private Task<long> ReadOwningTeamIdAsync(CancellationToken cancellationToken)
    {
        long projectId = plan.Task.ProjectId;
        return db.Projects.IgnoreQueryFilters().Where(project => project.Id == projectId).Select(project => project.TeamId).SingleAsync(cancellationToken);
    }

    /// <summary>Gives to nobody the copies of a team that is retired, or to the Intake of the first copy's team where nobody's tasks would be that team's.</summary>
    private async Task LeaveRetiredTeamsAsync(CancellationToken cancellationToken)
    {
        long owningId = await ReadOwningTeamIdAsync(cancellationToken);
        long[] teamIds = _copies.Values.Select(copy => copy.AssigneeTeamId ?? owningId).Distinct().ToArray();
        HashSet<long> retiredIds = await db.ReadRetiredTeamsAsync(teamIds, cancellationToken);
        foreach (TaskItem copy in _copies.Values.Where(copy => retiredIds.Contains(copy.AssigneeTeamId ?? owningId)))
        {
            if (retiredIds.Contains(owningId) && _copies[plan.Task.Id].AssigneeTeamId is { } teamId)
                copy.SendToIntake(teamId, plan.Now);
            else
                copy.LeaveTeam();
        }
    }

    /// <summary>Sends to their team's Intake the copies whose assignee may no longer have them.</summary>
    private async Task LandWithoutAssigneeAsync(CancellationToken cancellationToken)
    {
        var seats = _copies.Values
            .Where(copy => copy.AssigneeId is not null)
            .GroupBy(copy => new { TeamId = copy.AssigneeTeamId!.Value, PersonId = copy.AssigneeId!.Value })
            .OrderBy(copiesInSeat => copiesInSeat.Key.PersonId);
        foreach (var copiesInSeat in seats)
        {
            if (await db.HoldsAssignableSeatAsync(copiesInSeat.Key.TeamId, copiesInSeat.Key.PersonId, cancellationToken))
                continue;

            foreach (TaskItem copy in copiesInSeat)
                copy.SendToIntake(copiesInSeat.Key.TeamId, plan.Now);
        }
    }

    private async Task CopyAttachmentsAsync(IQueryable<long> treeIds, CancellationToken cancellationToken)
    {
        List<Attachment> attachments = await db.Attachments.AsNoTracking().OnTasksThemselves()
            .Where(attachment => treeIds.Contains(attachment.TaskId!.Value) && attachment.Answers == null)
            .ToListAsync(cancellationToken);
        db.Attachments.AddRange(attachments.Select(attachment => CopyOf(attachment, _copies[attachment.TaskId!.Value])));
    }

    private static TaskFieldValue CopyOf(TaskFieldValue value, TaskItem copy)
    {
        TaskFieldValue copied = new() { Task = copy, CustomFieldId = value.CustomFieldId, SearchText = value.SearchText };
        copied.Set(value);
        return copied;
    }

    private static TaskTag CopyOf(TaskTag tag, TaskItem copy) => new() { Task = copy, TagId = tag.TagId };

    private static TaskFollower CopyOf(TaskFollower follower, TaskItem copy) => new() { Task = copy, PersonId = follower.PersonId };

    private static Attachment CopyOf(Attachment attachment, TaskItem copy)
    {
        Attachment copied = attachment.Copy();
        copied.Task = copy;
        return copied;
    }

    /// <summary>The ids of the task and every subtask below it.</summary>
    private IQueryable<long> TreeIds()
    {
        long taskId = plan.Task.Id;
        return db.TaskAncestors.Where(link => link.AncestorId == taskId).Select(link => link.TaskId).Concat(db.Tasks.Where(task => task.Id == taskId).Select(task => task.Id));
    }

    private TaskItem Copy(TaskItem original, List<long> aboveIds)
    {
        TaskItem copy = original.CopyShiftedBy(plan.Days, plan.Now);
        copy.Position = original.Position;
        if (original.ParentId is { } parentId && _copies.TryGetValue(parentId, out TaskItem? parent))
            copy.Parent = parent;
        else
            copy.ParentId = original.ParentId;

        copy.Ancestors = aboveIds.Select(id => _copies.TryGetValue(id, out TaskItem? above) ? new TaskAncestor { Ancestor = above } : new TaskAncestor { AncestorId = id }).ToList();
        return copy;
    }

    private async Task CopySectionsAsync(IQueryable<long> treeIds, CancellationToken cancellationToken)
    {
        List<SubtaskSection> sections = await db.SubtaskSections.AsNoTracking().Where(section => treeIds.Contains(section.TaskId)).ToListAsync(cancellationToken);
        Dictionary<long, SubtaskSection> copied = sections.ToDictionary(section => section.Id, section => new SubtaskSection { Task = _copies[section.TaskId], Name = section.Name, Position = section.Position });
        db.SubtaskSections.AddRange(copied.Values);
        List<TaskItem> sectioned = await db.Tasks.AsNoTracking().Where(task => treeIds.Contains(task.Id) && task.SectionId != null).ToListAsync(cancellationToken);
        foreach (TaskItem original in sectioned)
        {
            if (copied.TryGetValue(original.SectionId!.Value, out SubtaskSection? section))
                _copies[original.Id].Section = section;
            else
                _copies[original.Id].SectionId = original.SectionId;
        }

        await MakeRoomAmongSiblingsAsync(cancellationToken);
    }

    /// <summary>Makes the place of a subtask that repeats free among its siblings for its copy.</summary>
    private async Task MakeRoomAmongSiblingsAsync(CancellationToken cancellationToken)
    {
        TaskItem task = plan.Task;
        if (task.ParentId is not { } parentId)
            return;

        IQueryable<TaskItem> siblings = db.Tasks.IgnoreQueryFilters().Where(other => other.ParentId == parentId && other.SectionId == task.SectionId && other.Position >= task.Position);
        await changes.UpdateInBulkAsync(new BulkUpdate<TaskItem>(siblings, setters => setters.SetProperty(other => other.Position, other => other.Position + 1), [new LiveItem(LiveItemKind.Task, parentId)]), cancellationToken);
    }

    /// <summary>Gives the copies the Homes of the originals: the copy of the task sits just above it, and each other copy comes last in its section.</summary>
    private async Task CopyHomesAsync(IQueryable<long> treeIds, CancellationToken cancellationToken)
    {
        List<TaskHome> homes = await db.TaskHomes.AsNoTracking().Where(home => treeIds.Contains(home.TaskId)).ToListAsync(cancellationToken);
        foreach (TaskHome home in homes)
        {
            TaskHome copied = new() { Task = _copies[home.TaskId], ProjectId = home.ProjectId, SectionId = home.SectionId, Position = home.Position };
            if (home.TaskId == plan.Task.Id)
                await MakeRoomAsync(home, cancellationToken);
            else
                copied.Position = await NextPlaceAsync(home, cancellationToken);

            db.TaskHomes.Add(copied);
        }
    }

    private async Task MakeRoomAsync(TaskHome home, CancellationToken cancellationToken)
    {
        IQueryable<TaskHome> below = db.TaskHomes.IgnoreQueryFilters().Where(other => other.ProjectId == home.ProjectId && other.SectionId == home.SectionId && other.Position >= home.Position);
        await changes.UpdateInBulkAsync(new BulkUpdate<TaskHome>(below, setters => setters.SetProperty(other => other.Position, other => other.Position + 1), [new LiveItem(LiveItemKind.Project, home.ProjectId)]), cancellationToken);
    }

    private async Task<int> NextPlaceAsync(TaskHome home, CancellationToken cancellationToken)
    {
        (long, long?) section = (home.ProjectId, home.SectionId);
        if (!_nextPlaces.TryGetValue(section, out int place))
            place = await db.SectionsOfProject(home.ProjectId).NextPlaceAsync(home.SectionId, cancellationToken);

        _nextPlaces[section] = place + 1;
        return place;
    }

    private async Task RecordCreationsAsync(IReadOnlyList<TaskItem> originals, CancellationToken cancellationToken)
    {
        long[] ids = originals.Select(original => original.Id).ToArray();
        Dictionary<long, TaskActivity> creations = (await db.TaskActivities.AsNoTracking()
                .Where(entry => ids.Contains(entry.TaskId) && ActivityKindExtensions.CREATION_KINDS.Contains(entry.Kind)).ToListAsync(cancellationToken))
            .GroupBy(entry => entry.TaskId).ToDictionary(group => group.Key, group => group.OrderBy(entry => entry.Id).First());
        foreach (TaskItem original in originals)
        {
            TaskItem copy = _copies[original.Id];
            TaskActivity entry = activity.Record(copy, new ActivityChange(ActivityKind.CreatedByRepeat, To: original.Name, TargetId: original.Id)
            {
                AssigneeId = copy.AssigneeId,
                AssigneeTeamId = copy.AssigneeTeamId,
            });
            if (creations.TryGetValue(original.Id, out TaskActivity? creation))
                (entry.ActorId, entry.ActorKind, entry.RuleId, entry.SetOffByKind, entry.SetOffById) = (creation.ActorId, creation.ActorKind, creation.RuleId, creation.SetOffByKind, creation.SetOffById);
        }
    }
}
