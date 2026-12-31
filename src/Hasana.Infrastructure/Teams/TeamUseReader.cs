using Hasana.Application.Forms;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Rules;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.ProjectTemplates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Teams;

internal sealed class TeamUseReader(
    HasanaDbContext db,
    IWorkChanges changes,
    IRuleUseService rules,
    ITemplateRules templateRules,
    IVisibility visibility,
    IProjectActivityLog activity,
    ICurrentSession session,
    TimeProvider clock) : ITeamUseReader
{
    public async Task<TeamUses> ReadAsync(long teamId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<Project> projects = db.Projects.Where(scope.Projects);
        IQueryable<TaskTemplate> taskTemplates = db.TaskTemplates.Where(template => template.Tasks.Any(task => task.AssigneeTeamId == teamId || task.Expected.Any(expected => expected.ApproverTeamId == teamId)));
        IQueryable<Form> forms = db.Forms.Where(form => form.IntakeTeamId == teamId);
        IQueryable<ProjectTemplate> templates = db.ProjectTemplates.Where(scope.ProjectTemplates);
        IQueryable<ProjectTemplatePart> templateForms = db.TemplateFormsSendingTo(teamId).Where(part => db.ProjectTemplates.Any(template => template.Id == part.ProjectTemplateId));
        List<TeamUse> uses =
        [
            .. await taskTemplates.Where(template => projects.Any(project => project.Id == template.ProjectId) || templates.Any(own => own.Id == template.ProjectTemplateId))
                .Select(TeamUse.FROM_TASK_TEMPLATE).ToListAsync(cancellationToken),
            .. await forms.Where(form => projects.Any(project => project.Id == form.ProjectId)).Select(TeamUse.FROM_FORM).ToListAsync(cancellationToken),
            .. await templateForms.Where(part => templates.Any(template => template.Id == part.ProjectTemplateId)).Select(TeamUse.FROM_TEMPLATE_FORM).ToListAsync(cancellationToken),
        ];
        var candidates = await db.TemplateRulesThatMayName(new MentionLink(MentionKind.Team, teamId)).AsNoTracking().Include(part => part.ProjectTemplate).OrderBy(part => part.ProjectTemplate.Name).ThenBy(part => part.Position)
            .Select(part => new { Rule = part, IsReadable = templates.Any(template => template.Id == part.ProjectTemplateId) }).ToListAsync(cancellationToken);
        var naming = candidates.Where(found => templateRules.IsNamingTeam(found.Rule, teamId, cancellationToken)).ToList();
        RulesAndFormsInUse inUse = await rules.FindRulesAndFormsUsingAsync(new RuleUseQuery { Thing = RuleThing.Team, Ids = [teamId] }, cancellationToken);
        return TeamUses.From(new TeamUsesReadout(inUse, naming.Where(found => found.IsReadable).Select(found => TeamRuleInTemplate.From(found.Rule)).ToList(), uses)
        {
            TemplateRuleCount = naming.Count,
            TemplatesAndFormsCount = await taskTemplates.CountAsync(cancellationToken) + await forms.CountAsync(cancellationToken) + await templateForms.CountAsync(cancellationToken),
        });
    }

    public async Task ForgetAsync(long teamId, CancellationToken cancellationToken)
    {
        await ForgetAssigneeAsync(teamId, cancellationToken);
        await ForgetApproverAsync(teamId, cancellationToken);
        foreach (Form form in await db.Forms.IgnoreQueryFilters().Include(form => form.Project).Where(form => form.IntakeTeamId == teamId).ToListAsync(cancellationToken))
        {
            form.SendTo(FormTarget.InPlaceOf(teamId), form.Project.TeamId);
            activity.Record(form.ProjectId, new ProjectActivityChange(ProjectActivityKind.FormTargetChanged) { FromLabelOrName = form.Name });
        }

        foreach (ProjectTemplatePart part in await db.TemplateFormsSendingTo(teamId).ToListAsync(cancellationToken))
        {
            FormContentForm content = part.Read<FormContentForm>();
            content.Target = FormTarget.InPlaceOf(teamId);
            part.Save(new ProjectTemplatePartSave(content.ToPartContent(), session.RequirePersonId(), clock.GetUtcNow()));
        }
    }

    /// <summary>Has the tasks of Task templates given to the team with <paramref name="teamId" /> be given to nobody in its place.</summary>
    private async Task ForgetAssigneeAsync(long teamId, CancellationToken cancellationToken)
    {
        IQueryable<TaskTemplateTask> tasks = db.TaskTemplateTasks.IgnoreQueryFilters().Where(task => task.AssigneeTeamId == teamId);
        long[] projectIds = await tasks.Where(task => task.TaskTemplate.ProjectId != null).Select(task => task.TaskTemplate.ProjectId!.Value).Distinct().ToArrayAsync(cancellationToken);
        await changes.UpdateInBulkAsync(new BulkUpdate<TaskTemplateTask>(tasks, set => set
            .SetProperty(task => task.AssigneeKind, TemplateAssigneeKind.Nobody)
            .SetProperty(task => task.AssigneeId, (long?)null)
            .SetProperty(task => task.AssigneeTeamId, (long?)null)
            .SetProperty(task => task.DeletedTeamId, teamId), ItemsOf(projectIds)), cancellationToken);
    }

    /// <summary>Has whoever hands over what the team with <paramref name="teamId" /> was to approve in Task templates name somebody, and marks those templates as changed.</summary>
    private async Task ForgetApproverAsync(long teamId, CancellationToken cancellationToken)
    {
        IQueryable<TaskTemplate> templates = db.TaskTemplates.IgnoreQueryFilters().Where(template => template.Tasks.Any(task => task.Expected.Any(expected => expected.ApproverTeamId == teamId)));
        long[] projectIds = await templates.Where(template => template.ProjectId != null).Select(template => template.ProjectId!.Value).Distinct().ToArrayAsync(cancellationToken);
        (long? callerId, DateTimeOffset? now) = (session.RequirePersonId(), clock.GetUtcNow());
        await changes.UpdateInBulkAsync(new BulkUpdate<TaskTemplate>(templates, set => set
            .SetProperty(template => template.Version, template => template.Version + 1)
            .SetProperty(template => template.ChangedById, callerId)
            .SetProperty(template => template.ChangedAt, now), ItemsOf(projectIds)), cancellationToken);
        await changes.UpdateInBulkAsync(new BulkUpdate<TemplateExpectedDeliverable>(db.TemplateExpectedDeliverables.IgnoreQueryFilters().Where(expected => expected.ApproverTeamId == teamId), set => set
            .SetProperty(expected => expected.ApproverKind, ExpectedApproverKind.Somebody)
            .SetProperty(expected => expected.ApproverTeamId, (long?)null), []), cancellationToken);
    }

    private static IReadOnlyList<LiveItem> ItemsOf(IEnumerable<long> projectIds) => projectIds.Select(id => new LiveItem(LiveItemKind.Project, id)).ToList();
}
