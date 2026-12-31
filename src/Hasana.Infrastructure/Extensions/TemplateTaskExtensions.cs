using Hasana.Application.TaskTemplates;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.TaskTemplates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class TemplateTaskExtensions
{
    /// <summary><paramref name="tasks" /> with everything each holds loaded, but what is of a deleted project, and the names it is shown by.</summary>
    public static IQueryable<TaskTemplateTask> WithParts(this IQueryable<TaskTemplateTask> tasks) => tasks
        .Include(task => task.Assignee)
        .Include(task => task.AssigneeTeam)
        .Include(task => task.DeletedTeam)
        .Include(task => task.AssigneeRole)
        .Include(task => task.Fields).ThenInclude(value => value.CustomField)
        .Include(task => task.OwnFields).ThenInclude(value => value.Field).ThenInclude(field => field.Options)
        .Include(task => task.Tags).ThenInclude(tag => tag.Tag)
        .Include(task => task.Followers).ThenInclude(follower => follower.Person)
        .Include(task => task.Projects).ThenInclude(listing => listing.Project)
        .Include(task => task.Attachments.OrderBy(file => file.Id)).ThenInclude(file => file.AddedBy)
        .Include(task => task.BlockedBy)
        .Include(task => task.Expected).ThenInclude(expected => expected.Kind)
        .Include(task => task.Expected).ThenInclude(expected => expected.Approver)
        .Include(task => task.Expected).ThenInclude(expected => expected.ApproverTeam)
        .Include(task => task.Expected).ThenInclude(expected => expected.ApproverRole)
        .AsSplitQuery();

    /// <summary>The Task templates of <paramref name="templates" />, by name, their project, their Text pictures and their tasks with their parts, not tracked.</summary>
    public static async Task<List<TaskTemplate>> ReadWithPartsAsync(this HasanaDbContext db, IQueryable<TaskTemplate> templates, CancellationToken cancellationToken)
    {
        List<TaskTemplate> found = await templates.AsNoTracking().Include(template => template.Project).Include(template => template.Attachments.Where(file => file.IsTextPicture)).OrderBy(template => template.Name.ToLower()).ThenBy(template => template.Id).ToListAsync(cancellationToken);
        long[] ids = found.Select(template => template.Id).ToArray();
        ILookup<long, TaskTemplateTask> tasks = (await db.TaskTemplateTasks.AsNoTracking().WithParts().Where(task => ids.Contains(task.TaskTemplateId)).ToListAsync(cancellationToken))
            .ToLookup(task => task.TaskTemplateId);
        foreach (TaskTemplate template in found)
            template.Tasks = tasks[template.Id].ToList();

        return found;
    }

    /// <summary>The values <paramref name="task" />, read with its parts, gives for Custom fields of projects and for those of the project template it belongs to.</summary>
    public static IReadOnlyList<TemplateTaskField> FieldValues(this TaskTemplateTask task) => task.Fields.Concat(task.OwnFields.Select(own =>
    {
        TemplateTaskField value = TemplateTaskField.Of(own.FieldId, own);
        value.CustomField = own.Field.ToCustomField();
        return value;
    })).ToList();

    /// <summary>Has <paramref name="task" /> given to <paramref name="assignee" />.</summary>
    public static void GiveTo(this TaskTemplateTask task, TemplateAssignee assignee)
    {
        task.AssigneeKind = assignee.Kind;
        task.AssigneeId = assignee.PersonId;
        task.AssigneeTeamId = assignee.TeamId;
        task.AssigneeRoleId = assignee.RoleId;
        task.DeletedTeamId = assignee.DeletedTeamId;
    }

    /// <summary>The ids of the Custom fields <paramref name="task" /> gives a value for.</summary>
    public static IEnumerable<long> FieldIds(this TaskTemplateTask task) => task.Fields.Select(value => value.CustomFieldId).Concat(task.OwnFields.Select(value => value.FieldId));

    /// <summary>Has <paramref name="task" /> give <paramref name="answer" /> for <paramref name="field" />, one of a project or of the project template the task belongs to.</summary>
    public static void Give(this TaskTemplateTask task, CustomField field, FieldAnswer answer)
    {
        if (field.ProjectId == ProjectTemplate.NEW_PROJECT_ID)
        {
            if (task.OwnFields.Find(held => held.FieldId == field.Id) is { } own)
                own.Set(answer);
            else
                task.OwnFields.Add(TemplateTaskOwnField.Of(field.Id, answer));

            return;
        }

        if (task.Fields.Find(held => held.CustomFieldId == field.Id) is { } value)
            value.Set(answer);
        else
            task.Fields.Add(TemplateTaskField.Of(field.Id, answer));
    }

    /// <summary>
    ///     The projects each of <paramref name="tasks" />, in their order, lives in: the one with <paramref name="projectId" /> and those that list it or a task above it, which are
    ///     skipped unless they are among <paramref name="usableIds" />.
    /// </summary>
    public static IReadOnlyList<TemplateTaskHomes> HomesAlong(this IEnumerable<TaskTemplateTask> tasks, long projectId, IReadOnlySet<long> usableIds) =>
        TaskTemplate.ProjectsAlong(tasks.Select(task => (task.Depth, task.Projects.Select(project => project.ProjectId))), projectId)
            .Select(ids => TemplateTaskHomes.Of(ids, usableIds.Append(projectId).ToHashSet())).ToList();
}
