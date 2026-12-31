using Hasana.Application.Calendar;
using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Attachments;
using Hasana.Domain.Calendar;
using Hasana.Domain.Comments;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.TaskTemplates;

internal sealed class TasksAsTemplates(HasanaDbContext db, IMarkdownText markdownText, IWorkingCalendarService calendars, IVisibility visibility, TimeProvider clock) : ITasksAsTemplates
{
    public async Task<TaskTemplate> ReadAsync(TaskItem task, long projectId, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> tree = db.Tasks.Where(item => item.Id == task.Id || item.Ancestors.Any(above => above.AncestorId == task.Id));
        if (await tree.CountAsync(cancellationToken) > TaskTemplate.MAX_SUBTASKS + 1)
            throw new RefusedException(Refusal.TooManyTemplateSubtasks);

        List<TaskItem> items = await tree.AsNoTracking().Include(item => item.Project).Include(item => item.Section).ToListAsync(cancellationToken);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        DayCount count = new(calendar, task.StartDate ?? calendar.DayOf(task.CreatedAt));
        ILookup<long?, TaskItem> below = items.OrderBy(item => item.Section?.Position ?? 0).ThenBy(item => item.Position).ThenBy(item => item.Id).ToLookup(item => item.ParentId);
        List<TaskTemplateTask> tasks = new();
        AddWithSubtasks(items.Single(item => item.Id == task.Id), 0);
        await AddPartsAsync(tasks, projectId, cancellationToken);
        return new TaskTemplate { ProjectId = projectId, Tasks = tasks };

        void AddWithSubtasks(TaskItem item, int depth)
        {
            TaskTemplateTask held = Read(item, count, cancellationToken);
            (held.Depth, held.Position) = (depth, tasks.Count + 1);
            tasks.Add(held);
            foreach (TaskItem subtask in below[item.Id])
                AddWithSubtasks(subtask, depth + 1);
        }
    }

    /// <summary>What a template holds of <paramref name="item" /> itself; the Requested date of one another team has stands for its Due date.</summary>
    private TaskTemplateTask Read(TaskItem item, DayCount count, CancellationToken cancellationToken)
    {
        bool isForAnotherTeam = item.AssigneeTeamId is { } teamId && teamId != item.Project.TeamId;
        int? dueAfter = count.To(item.DueDate ?? (isForAnotherTeam ? item.RequestedDate : null));
        TaskTemplateTask task = new()
        {
            Id = item.Id,
            Name = item.Name,
            StartAfter = dueAfter is null ? null : count.To(item.StartDate),
            DueAfter = dueAfter,
            AssigneeKind = (item.AssigneeTeamId, item.AssigneeId) switch
            {
                (null, _) => TemplateAssigneeKind.Nobody,
                (_, null) => TemplateAssigneeKind.Team,
                _ => TemplateAssigneeKind.Person,
            },
            AssigneeId = item.AssigneeId,
            AssigneeTeamId = item.AssigneeTeamId,
            IsMilestone = item.IsMilestone,
            Repeat = dueAfter is null ? null : TemplateRepeat.Of(item.Repeat?.Pattern),
        };
        task.Describe(StoredText.Of(item.Description, markdownText, cancellationToken));
        return task;
    }

    /// <summary>Adds to <paramref name="tasks" /> what the caller may read on the task each is from, and the dependencies between the subtasks among them.</summary>
    private async Task AddPartsAsync(IReadOnlyList<TaskTemplateTask> tasks, long projectId, CancellationToken cancellationToken)
    {
        Dictionary<long, TaskTemplateTask> byId = tasks.ToDictionary(task => task.Id);
        long[] ids = [.. byId.Keys];
        long[] subtaskIds = ids[1..];
        foreach (TaskFieldValue value in await db.TaskFieldValues.AsNoTracking().Include(value => value.CustomField).Where(value => ids.Contains(value.TaskId)).ToListAsync(cancellationToken))
        {
            TemplateTaskField field = TemplateTaskField.Of(value.CustomFieldId, value);
            field.CustomField = value.CustomField;
            byId[value.TaskId].Fields.Add(field);
        }

        foreach (TaskTag tag in await db.TaskTags.AsNoTracking().Include(tag => tag.Tag).Where(tag => ids.Contains(tag.TaskId)).ToListAsync(cancellationToken))
            byId[tag.TaskId].Tags.Add(new TemplateTaskTag { TagId = tag.TagId, Tag = tag.Tag });

        foreach (TaskFollower follower in await db.TaskFollowers.AsNoTracking().Where(follower => ids.Contains(follower.TaskId)).ToListAsync(cancellationToken))
            byId[follower.TaskId].Followers.Add(new TemplateTaskFollower { PersonId = follower.PersonId });

        foreach (ExpectedDeliverable expected in await db.ExpectedDeliverables.AsNoTracking().Where(expected => ids.Contains(expected.TaskId)).OrderBy(expected => expected.Id).ToListAsync(cancellationToken))
            byId[expected.TaskId].Expected.Add(new TemplateExpectedDeliverable { Values = expected.Values });

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<Project> readable = db.Projects.Where(scope.Projects);
        foreach (TaskHome home in await db.TaskHomes.AsNoTracking().Where(home => ids.Contains(home.TaskId) && home.ProjectId != projectId && readable.Any(project => project.Id == home.ProjectId)).ToListAsync(cancellationToken))
            byId[home.TaskId].Projects.Add(new TemplateTaskProject { ProjectId = home.ProjectId });

        List<Attachment> files = await db.Attachments.AsNoTracking().OnTasksThemselves()
            .Where(file => ids.Contains(file.TaskId!.Value) && file.Answers == null)
            .OrderBy(file => file.Id).ToListAsync(cancellationToken);
        foreach (Attachment file in files)
            byId[file.TaskId!.Value].Attachments.Add(file);

        foreach (Dependency link in await db.Dependencies.AsNoTracking().Where(link => subtaskIds.Contains(link.BlockingTaskId) && subtaskIds.Contains(link.BlockedTaskId)).ToListAsync(cancellationToken))
            byId[link.BlockedTaskId].BlockedBy.Add(new TemplateDependency { BlockingTaskId = link.BlockingTaskId, Type = link.Type });
    }

    /// <summary>Counts the Working days from <paramref name="DayOfUse" />, which stands for the day a template is used.</summary>
    private readonly record struct DayCount(WorkingCalendar Calendar, DateOnly DayOfUse)
    {
        /// <summary>How many Working days after the first day <paramref name="date" /> is, from 0 to the most a template holds; null for none.</summary>
        public int? To(DateOnly? date) => date is { } day ? Math.Min(Calendar.WorkingDaysBetween(DayOfUse, day), TaskTemplate.MAX_DAYS_AFTER_USE) : null;
    }
}
