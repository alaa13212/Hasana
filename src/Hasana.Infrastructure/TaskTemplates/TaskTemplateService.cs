using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.RichText;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Validation;
using Hasana.Domain.Comments;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Templates;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.ProjectTemplates;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.TaskTemplates;

internal sealed class TaskTemplateService(
    HasanaDbContext db,
    IWorkChanges changes,
    IProjectAccess projects,
    ITaskTemplateAccess access,
    IProjectTemplateAccess projectTemplates,
    ITemplateReading reading,
    ITemplateSaving saving,
    ITemplateExpected expected,
    ITemplateTasks templateTasks,
    ITemplateCopies copies,
    ITasksAsTemplates tasksAsTemplates,
    INewTaskMentions mentions,
    ITaskHands hands,
    ITaskNameLabels nameLabels,
    IRichText richText,
    ISelfSavedTexts texts,
    ITemplateDescriptionHistory descriptions,
    IReplacedDescriptions replacements,
    ITextPictures pictures,
    IMarkdownText markdownText,
    ICurrentSession session,
    TimeProvider clock) : ITaskTemplateService
{
    public async Task<ProjectTaskTemplates> GetTemplatesAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await projects.RequireReadAsync(projectId, cancellationToken);
        List<TaskTemplateSummary> templates = await db.TaskTemplates.Where(template => template.ProjectId == projectId)
            .OrderBy(template => template.Name.ToLower()).ThenBy(template => template.Id).Select(TaskTemplateSummary.FROM_TEMPLATE).ToListAsync(cancellationToken);
        return new ProjectTaskTemplates(TaskTemplateProject.From(project), await access.CanChangeAsync(project, cancellationToken), templates);
    }

    public async Task<TaskTemplateDetail> GetTemplateAsync(long templateId, CancellationToken cancellationToken)
    {
        TaskTemplateHome home = await access.FindHomeAsync(templateId, cancellationToken);
        TaskTemplate template = await db.TaskTemplates.AsNoTracking().Include(item => item.Project!.Team).Include(item => item.CreatedBy).Include(item => item.ChangedBy)
                                    .SingleOrDefaultAsync(item => item.Id == templateId, cancellationToken)
                                ?? throw new RefusedException(Refusal.UnknownTaskTemplate);
        if (home.ProjectTemplateId is { } projectTemplateId)
            template.ProjectTemplate = await projectTemplates.ReadSetupAsync(projectTemplateId, cancellationToken);

        bool canChange = template.ProjectTemplate is { } own ? await projectTemplates.CanChangePartsAsync(own.TeamId, cancellationToken) : await access.CanChangeAsync(template.Project!, cancellationToken);
        return TaskTemplateDetail.From(template, new TaskTemplateReadout(await reading.ReadAsync(template, canChange, cancellationToken), canChange)
        {
            Own = template.ProjectTemplate is { } setup ? TemplateOwnLists.From(setup, setup.OwnFields()) : null,
        });
    }

    public async Task<long> CreateTemplateAsync(NewTaskTemplateForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskTemplate? added = null;
        TaskTemplateHome home = form.ProjectTemplateId is null ? new TaskTemplateHome(form.ProjectId, null) : new TaskTemplateHome(null, form.ProjectTemplateId);
        await ChangeAsync(home, async () =>
        {
            await RequireRoomAsync(home, cancellationToken);
            string name = form.Name.Trim();
            added = new TaskTemplate
            {
                ProjectId = home.ProjectId,
                ProjectTemplateId = home.ProjectTemplateId,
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
        RequireMakesTasks(form);
        await access.RequireChangeAsync(form.TemplateId, cancellationToken);
        WrittenTemplate written = saving.Read(form, cancellationToken);
        await ChangeTemplateAsync(form.TemplateId, async template =>
        {
            if (template.Version != form.Version)
                throw new RefusedException(Refusal.TaskTemplateSavedMeanwhile);

            IReadOnlyList<StoredText> owned = await pictures.OwnAsync(TextOwner.TaskTemplate(template.Id), written.Descriptions, cancellationToken);
            await saving.SaveAsync(template, written with { Descriptions = owned.Select(TextLimit.OF_DESCRIPTION.RequireFitting).ToList() }, cancellationToken);
            template.Name = form.Name.Trim();
            template.MarkChanged(session.RequirePersonId(), clock.GetUtcNow());
            await pictures.FollowAsync(TextOwner.TaskTemplate(template.Id), cancellationToken);
        }, cancellationToken);
    }

    public async Task<SavedDescription> DescribeTaskAsync(TemplateTaskDescriptionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireChangeAsync(form.TemplateId, cancellationToken);
        StoredText description = TextLimit.OF_DESCRIPTION.Store(form.Description, markdownText, cancellationToken);
        StandingText? standing = null;
        await ChangeTemplateAsync(form.TemplateId, async template =>
        {
            TaskTemplateTask task = await db.TaskTemplateTasks.SingleOrDefaultAsync(item => item.Id == form.TemplateTaskId && item.TaskTemplateId == template.Id, cancellationToken)
                                    ?? throw new RefusedException(Refusal.InvalidTemplateTasks);
            StoredText owned = TextLimit.OF_DESCRIPTION.RequireFitting(await pictures.OwnAsync(TextOwner.TaskTemplate(template.Id), description, cancellationToken));
            (string previous, WrittenText written) = (task.Description, WrittenText.From(form, owned));
            standing = await texts.DescribeAsync(task, written, cancellationToken);
            if (!standing.DidChange)
                return;

            template.MarkDescribed(session.RequirePersonId(), clock.GetUtcNow());
            TemplateDescriptionChange? change = await descriptions.RecordAsync(new TemplateDescriptionEdit(task, previous), cancellationToken);
            await replacements.TellAsync(new DescriptionReplacement(task, previous, written, change), cancellationToken);
            await pictures.FollowAsync(TextOwner.TaskTemplate(template.Id), cancellationToken);
        }, cancellationToken);
        return (await richText.ShowAsync(standing!.Text, canEdit: true, cancellationToken)).AsSaved(standing);
    }

    public Task DeleteTemplateAsync(long templateId, CancellationToken cancellationToken) =>
        ChangeTemplateAsync(templateId, template =>
        {
            template.Delete(session.RequirePersonId(), clock.GetUtcNow());
            return Task.CompletedTask;
        }, cancellationToken);

    public async Task<TaskFromTemplate> CreateTaskAsync(TaskFromTemplateForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long projectId = await access.FindProjectIdAsync(form.TemplateId, cancellationToken);
        long[] projectIds = await db.TaskTemplateTasks.Where(task => task.TaskTemplateId == form.TemplateId).SelectMany(task => task.Projects).Select(listing => listing.ProjectId)
            .Distinct().ToArrayAsync(cancellationToken);
        MadeTasks? made = null;
        await changes.ChangeTogetherAsync(async () =>
        {
            await changes.ChangeOnProjectsAsync([projectId, .. projectIds], async () =>
            {
                await projects.RequireWorkOnProjectAsync(projectId, cancellationToken);
                TaskTemplate template = await ReadWithPartsAsync(form.TemplateId, cancellationToken);
                if (template.Tasks.SelectMany(task => task.Projects).Any(listing => !projectIds.Contains(listing.ProjectId)))
                    throw new RefusedException(Refusal.TaskTemplateSavedMeanwhile);

                made = await templateTasks.MakeAsync(template, new TemplateUse(form.Name.Trim(), form.SectionId), cancellationToken);
                long taskId = made.TaskIds[0];
                await nameLabels.TakeFromNamesAsync([await db.Tasks.SingleAsync(task => task.Id == taskId, cancellationToken)], cancellationToken);
            }, cancellationToken);
            await mentions.SettleAsync(made!.TaskIds, cancellationToken);
        }, cancellationToken);
        return TaskFromTemplate.From(made!.TaskIds[0], new TaskFromTemplateReadout(made.LeftOut, made.Diverted));
    }

    public async Task<SavedTaskTemplate> CopyTemplateAsync(CopyTaskTemplateForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long fromId = await access.FindProjectIdAsync(form.TemplateId, cancellationToken);
        long projectId = form.ProjectId!.Value;
        access.RequirePerson();
        SavedTaskTemplate? saved = null;
        await changes.ChangeOnProjectsAsync([fromId, projectId], async () =>
        {
            await access.FindProjectIdAsync(form.TemplateId, cancellationToken);
            Project project = await projects.RequireWorkOnProjectAsync(projectId, cancellationToken);
            await RequireRoomAsync(new TaskTemplateHome(projectId, null), cancellationToken);
            saved = await copies.CopyAsync(await ReadWithPartsAsync(form.TemplateId, cancellationToken), project, cancellationToken);
        }, cancellationToken);
        return saved!;
    }

    public async Task<SavedTaskTemplate> SaveTaskAsTemplateAsync(TaskAsTemplateForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        access.RequirePerson();
        SavedTaskTemplate? saved = null;
        await changes.ChangeTaskHomeAsync(new HomeKey(form.TaskId, form.ProjectId), async task =>
        {
            Project project = await projects.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
            if (!await db.HomesOf(task.Id).AnyAsync(home => home.ProjectId == project.Id, cancellationToken))
                throw new RefusedException(Refusal.TaskNotInProject);

            await RequireRoomAsync(new TaskTemplateHome(project.Id, null), cancellationToken);
            TaskTemplate template = await tasksAsTemplates.ReadAsync(task, project.Id, cancellationToken);
            template.Name = form.Name.Trim();
            saved = await copies.CopyAsync(template, project, cancellationToken);
        }, cancellationToken);
        return saved!;
    }

    public Task<IReadOnlyList<TeamChoice>> GetAssigneeChoicesAsync(CancellationToken cancellationToken) => hands.ListDestinationsAsync(cancellationToken);

    public async Task<ExpectedDeliverableOptions> GetExpectedOptionsAsync(long templateId, CancellationToken cancellationToken)
    {
        await access.RequireChangeAsync(templateId, cancellationToken);
        TaskTemplate template = await db.TaskTemplates.AsNoTracking().Include(item => item.Project).Include(item => item.ProjectTemplate!.Roles).SingleOrDefaultAsync(item => item.Id == templateId, cancellationToken)
                                ?? throw new RefusedException(Refusal.UnknownTaskTemplate);
        return await expected.ReadOptionsAsync(template, cancellationToken);
    }

    /// <summary>Refuses unless the tasks of <paramref name="form" /> are one task followed by its subtasks, each with a whole assignee, that can be made as they say.</summary>
    private static void RequireMakesTasks(TaskTemplateForm form)
    {
        if (!TaskTemplate.IsOutline(form.Tasks.Select(task => task.Depth).ToList()))
            throw new RefusedException(Refusal.InvalidTemplateTasks);

        List<TemplateAssignee> incomplete = form.Tasks.Select(task => task.Assignee).Where(assignee => !assignee.IsComplete).Distinct().ToList();
        if (incomplete.Count > 0)
            throw new TemplateAssigneesRefusedException(new TemplateAssigneesRefusal(Refusal.InvalidTemplateAssignee, incomplete));

        if (form.CheckTasks() is { } refusal)
            throw new RefusedException(refusal);
    }

    /// <summary>Refuses with <see cref="Refusal.TooManyTaskTemplates" /> unless <paramref name="home" /> can hold another template.</summary>
    private async Task RequireRoomAsync(TaskTemplateHome home, CancellationToken cancellationToken)
    {
        if (await db.TaskTemplates.CountAsync(template => template.ProjectId == home.ProjectId && template.ProjectTemplateId == home.ProjectTemplateId, cancellationToken) >= TaskTemplate.MAX_PER_PROJECT)
            throw new RefusedException(Refusal.TooManyTaskTemplates);
    }

    /// <summary>The template with <paramref name="templateId" />, its project and its tasks with their parts, not tracked.</summary>
    private async Task<TaskTemplate> ReadWithPartsAsync(long templateId, CancellationToken cancellationToken) =>
        (await db.ReadWithPartsAsync(db.TaskTemplates.Where(template => template.Id == templateId), cancellationToken)).SingleOrDefault() ?? throw new RefusedException(Refusal.UnknownTaskTemplate);

    /// <summary>Runs <paramref name="decide" /> while holding <paramref name="home" />, once the caller may change its Task templates.</summary>
    private Task ChangeAsync(TaskTemplateHome home, Func<Task> decide, CancellationToken cancellationToken)
    {
        access.RequirePerson();
        return home.ProjectTemplateId is { } projectTemplateId
            ? projectTemplates.ChangePartsAsync(projectTemplateId, _ => decide(), cancellationToken)
            : changes.ChangeProjectAsync(home.ProjectId!.Value, decide, cancellationToken);
    }

    private async Task ChangeTemplateAsync(long templateId, Func<TaskTemplate, Task> change, CancellationToken cancellationToken)
    {
        TaskTemplateHome home = await access.FindHomeAsync(templateId, cancellationToken);
        await ChangeAsync(home, async () =>
        {
            TaskTemplate template = await db.TaskTemplates.Include(item => item.Project).SingleOrDefaultAsync(item => item.Id == templateId, cancellationToken)
                                    ?? throw new RefusedException(Refusal.UnknownTaskTemplate);
            if (home.ProjectTemplateId is { } projectTemplateId)
                template.ProjectTemplate = await db.ProjectTemplates.WithSetup().SingleAsync(item => item.Id == projectTemplateId, cancellationToken);

            await change(template);
        }, cancellationToken);
    }
}
