using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.TaskTemplates;

internal sealed class TaskTemplateService(
    HasanaDbContext db,
    IWorkChanges changes,
    IProjectAccess projects,
    IVisibility visibility,
    ITemplateTasks templateTasks,
    INewTaskMentions mentions,
    ITaskHands hands,
    IRichText richText,
    IMarkdownText markdownText,
    ICurrentSession session,
    TimeProvider clock) : ITaskTemplateService
{
    public async Task<ProjectTaskTemplates> GetTemplatesAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await projects.RequireReadAsync(projectId, cancellationToken);
        List<TaskTemplateSummary> templates = await db.TaskTemplates.Where(template => template.ProjectId == projectId)
            .OrderBy(template => template.Name.ToLower()).ThenBy(template => template.Id).Select(TaskTemplateSummary.FROM_TEMPLATE).ToListAsync(cancellationToken);
        return new ProjectTaskTemplates(TaskTemplateProject.From(project), await CanChangeAsync(project, cancellationToken), templates);
    }

    public async Task<TaskTemplateDetail> GetTemplateAsync(long templateId, CancellationToken cancellationToken)
    {
        await FindProjectIdAsync(templateId, cancellationToken);
        TaskTemplate template = await db.TaskTemplates.AsNoTracking().Include(item => item.Project.Team).Include(item => item.CreatedBy).Include(item => item.ChangedBy)
                                    .SingleOrDefaultAsync(item => item.Id == templateId, cancellationToken)
                                ?? throw new RefusedException(Refusal.UnknownTaskTemplate);
        bool canChange = await CanChangeAsync(template.Project, cancellationToken);
        return TaskTemplateDetail.From(template, new TaskTemplateReadout(await ReadTasksAsync(templateId, canChange, cancellationToken), canChange));
    }

    public async Task<long> CreateTemplateAsync(NewTaskTemplateForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskTemplate? added = null;
        await ChangeAsync(form.ProjectId, async () =>
        {
            if (await db.TaskTemplates.CountAsync(template => template.ProjectId == form.ProjectId, cancellationToken) >= TaskTemplate.MAX_PER_PROJECT)
                throw new RefusedException(Refusal.TooManyTaskTemplates);

            string name = form.Name.Trim();
            added = new TaskTemplate
            {
                ProjectId = form.ProjectId,
                Name = name,
                CreatedAt = clock.GetUtcNow(),
                CreatedById = session.RequirePersonId(),
                Tasks = [new TaskTemplateTask { Name = name, Position = 1 }],
            };
            db.TaskTemplates.Add(added);
        }, cancellationToken);
        return added!.Id;
    }

    public async Task ChangeTemplateAsync(TaskTemplateForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        RequireMakesTasks(form.Tasks);
        List<TaskTemplateTask> tasks = form.Tasks.Select(ToTask).ToList();
        PositionedList.Number(tasks);
        await ChangeTemplateAsync(form.TemplateId, async template =>
        {
            if (template.Version != form.Version)
                throw new RefusedException(Refusal.TaskTemplateSavedMeanwhile);

            List<TaskTemplateTask> replaced = await db.TaskTemplateTasks.Where(task => task.TaskTemplateId == template.Id).ToListAsync(cancellationToken);
            await RequireAssigneesAsync(form.Tasks.Select(task => task.Assignee).Except(replaced.Select(TemplateAssignee.From)).ToList(), cancellationToken);
            template.Name = form.Name.Trim();
            template.MarkChanged(session.RequirePersonId(), clock.GetUtcNow());
            db.TaskTemplateTasks.RemoveRange(replaced);
            template.Tasks.AddRange(tasks);
        }, cancellationToken);
    }

    public Task DeleteTemplateAsync(long templateId, CancellationToken cancellationToken) =>
        ChangeTemplateAsync(templateId, template =>
        {
            db.TaskTemplates.Remove(template);
            return Task.CompletedTask;
        }, cancellationToken);

    public async Task<long> CreateTaskAsync(TaskFromTemplateForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long projectId = await FindProjectIdAsync(form.TemplateId, cancellationToken);
        IReadOnlyList<long> made = [];
        await changes.ChangeTogetherAsync(async () =>
        {
            await changes.ChangeProjectAsync(projectId, async () =>
            {
                TaskTemplate template = await db.TaskTemplates.AsNoTracking().Include(item => item.Project).Include(item => item.Tasks)
                                            .SingleOrDefaultAsync(item => item.Id == form.TemplateId, cancellationToken)
                                        ?? throw new RefusedException(Refusal.UnknownTaskTemplate);
                made = await templateTasks.MakeAsync(template, form, cancellationToken);
            }, cancellationToken);
            await mentions.SettleAsync(made, cancellationToken);
        }, cancellationToken);
        return made[0];
    }

    public Task<IReadOnlyList<TeamChoice>> GetAssigneeChoicesAsync(CancellationToken cancellationToken) => hands.ListDestinationsAsync(cancellationToken);

    /// <summary>Refuses unless <paramref name="tasks" /> are one task followed by its subtasks, each with dates a task can have and a whole assignee.</summary>
    private static void RequireMakesTasks(IReadOnlyList<TemplateTaskForm> tasks)
    {
        if (!TaskTemplate.IsOutline(tasks.Select(task => task.Depth).ToList()))
            throw new RefusedException(Refusal.InvalidTemplateTasks);

        RequireNone(Refusal.InvalidTemplateAssignee, tasks.Select(task => task.Assignee).Where(assignee => !assignee.IsComplete));
        if (tasks.Select(task => task.CheckDates()).FirstOrDefault(refusal => refusal is not null) is { } misdated)
            throw new RefusedException(misdated);
    }

    /// <summary>Refuses with <paramref name="reason" /> when there are <paramref name="refused" /> assignees, naming them.</summary>
    private static void RequireNone(Refusal reason, IEnumerable<TemplateAssignee> refused)
    {
        List<TemplateAssignee> named = refused.Distinct().ToList();
        if (named.Count > 0)
            throw new TemplateAssigneesRefusedException(new TemplateAssigneesRefusal(reason, named));
    }

    private TaskTemplateTask ToTask(TemplateTaskForm form)
    {
        TaskTemplateTask task = new()
        {
            Depth = form.Depth,
            Name = form.Name.Trim(),
            StartAfter = form.StartAfter,
            DueAfter = form.DueAfter,
            AssigneeKind = form.Assignee.Kind,
            AssigneeId = form.Assignee.PersonId,
            AssigneeTeamId = form.Assignee.TeamId,
        };
        task.Describe(TextLimit.OF_DESCRIPTION.Store(form.Description, markdownText));
        return task;
    }

    /// <summary>Refuses with <see cref="Refusal.UnknownTeam" /> or <see cref="Refusal.AssigneeNotInTeam" /> unless each of <paramref name="added" /> can be given tasks, naming those that cannot.</summary>
    private async Task RequireAssigneesAsync(IReadOnlyList<TemplateAssignee> added, CancellationToken cancellationToken)
    {
        long[] teamIds = added.Select(assignee => assignee.TeamId).OfType<long>().Distinct().ToArray();
        List<long> known = await db.Teams.Where(team => teamIds.Contains(team.Id)).Select(team => team.Id).ToListAsync(cancellationToken);
        RequireNone(Refusal.UnknownTeam, added.Where(assignee => assignee.TeamId is { } teamId && !known.Contains(teamId)));
        List<TemplateAssignee> people = added.Where(assignee => assignee.Kind == TemplateAssigneeKind.Person).ToList();
        RequireNone(Refusal.AssigneeNotInTeam, people.Except(await ReadAssignableAsync(people, cancellationToken)));
    }

    /// <summary>Those of <paramref name="people" /> who are active, and no Guests, in the team named with them.</summary>
    private async Task<IReadOnlySet<TemplateAssignee>> ReadAssignableAsync(IReadOnlyList<TemplateAssignee> people, CancellationToken cancellationToken)
    {
        long[] personIds = people.Select(assignee => assignee.PersonId!.Value).ToArray();
        var seats = await db.TeamMemberships.Where(seat => personIds.Contains(seat.PersonId) && seat.Role != TeamRole.Guest && seat.Person.DeactivatedAt == null)
            .Select(seat => new { seat.PersonId, seat.TeamId }).ToListAsync(cancellationToken);
        return seats.Select(seat => TemplateAssignee.Person(seat.PersonId, seat.TeamId)).ToHashSet();
    }

    private async Task<IReadOnlyList<TemplateTaskView>> ReadTasksAsync(long templateId, bool canChange, CancellationToken cancellationToken)
    {
        List<TaskTemplateTask> tasks = await db.TaskTemplateTasks.AsNoTracking().Include(task => task.Assignee).Include(task => task.AssigneeTeam)
            .Where(task => task.TaskTemplateId == templateId).OrderBy(task => task.Position).ToListAsync(cancellationToken);
        IReadOnlyList<ShownText> descriptions = await richText.ShowAllAsync(tasks.Select(task => task.Description).ToList(), canChange, cancellationToken);
        List<TemplateAssignee> people = tasks.Where(task => task.AssigneeKind == TemplateAssigneeKind.Person).Select(TemplateAssignee.From).ToList();
        HashSet<TemplateAssignee> gone = people.Except(await ReadAssignableAsync(people, cancellationToken)).ToHashSet();
        return tasks.Zip(descriptions, (task, shown) =>
            TemplateTaskView.From(task, new TemplateTaskReadout(shown.Markdown, shown.Html, gone.Contains(TemplateAssignee.From(task))))).ToList();
    }

    /// <summary>Runs <paramref name="decide" /> while holding the project with <paramref name="projectId" />, once the caller may change its Task templates.</summary>
    private Task ChangeAsync(long projectId, Func<Task> decide, CancellationToken cancellationToken) =>
        session.IsAgent
            ? throw new RefusedException(Refusal.TaskTemplateChangeNotForAgents)
            : changes.ChangeProjectAsync(projectId, decide, cancellationToken);

    private async Task ChangeTemplateAsync(long templateId, Func<TaskTemplate, Task> change, CancellationToken cancellationToken) =>
        await ChangeAsync(await FindProjectIdAsync(templateId, cancellationToken), async () =>
            await change(await db.TaskTemplates.SingleOrDefaultAsync(template => template.Id == templateId, cancellationToken)
                         ?? throw new RefusedException(Refusal.UnknownTaskTemplate)), cancellationToken);

    /// <summary>The id of the project of a Task template; refuses with <see cref="Refusal.UnknownTaskTemplate" /> unless the caller may read the project.</summary>
    private async Task<long> FindProjectIdAsync(long templateId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.Projects.Where(scope.Projects).Where(project => db.TaskTemplates.Any(template => template.Id == templateId && template.ProjectId == project.Id))
                   .Select(project => (long?)project.Id).SingleOrDefaultAsync(cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownTaskTemplate);
    }

    private async Task<bool> CanChangeAsync(Project project, CancellationToken cancellationToken) =>
        !session.IsAgent && await projects.CanWorkAsync(project.TeamId, cancellationToken);
}
