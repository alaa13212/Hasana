using Hasana.Application.Forms;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Rules;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Application.Visibility;
using Hasana.Domain.Forms;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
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
        IQueryable<TaskTemplate> assigning = db.TaskTemplates.Where(template => template.Tasks.Any(task => task.AssigneeTeamId == teamId));
        IQueryable<Form> forms = db.Forms.Where(form => form.IntakeTeamId == teamId);
        HashSet<long> readableTemplateIds = (await db.ProjectTemplates.Where(scope.ProjectTemplates).Select(template => template.Id).ToListAsync(cancellationToken)).ToHashSet();
        List<TeamUse> uses =
        [
            .. await assigning.Where(template => template.ProjectId != null && projects.Any(project => project.Id == template.ProjectId))
                .Select(template => new TeamUse(TeamUseKind.TaskTemplate, template.Name, template.Project!.Name)).ToListAsync(cancellationToken),
            .. await assigning.Where(template => template.ProjectTemplateId != null && readableTemplateIds.Contains(template.ProjectTemplateId.Value))
                .Select(template => new TeamUse(TeamUseKind.TaskTemplate, template.Name, template.ProjectTemplate!.Name) { IsOfProjectTemplate = true }).ToListAsync(cancellationToken),
            .. await forms.Where(form => projects.Any(project => project.Id == form.ProjectId))
                .Select(form => new TeamUse(TeamUseKind.Form, form.Name, form.Project.Name)).ToListAsync(cancellationToken),
        ];
        int count = await assigning.CountAsync(cancellationToken) + await forms.CountAsync(cancellationToken);
        List<TeamRuleInTemplate> rulesInTemplates = [];
        foreach (ProjectTemplatePart part in await db.ProjectTemplateParts.AsNoTracking().Include(part => part.ProjectTemplate).OrderBy(part => part.ProjectTemplate.Name).ThenBy(part => part.Position).ToListAsync(cancellationToken))
        {
            bool isReadable = readableTemplateIds.Contains(part.ProjectTemplateId);
            if (part.Kind == ProjectTemplatePartKind.Form && part.Read<FormContentForm>().Target.TeamId == teamId)
            {
                count++;
                if (isReadable)
                    uses.Add(new TeamUse(TeamUseKind.Form, part.Name, part.ProjectTemplate.Name) { IsOfProjectTemplate = true });
            }
            else if (part.Kind == ProjectTemplatePartKind.Rule && isReadable && templateRules.IsNamingTeam(part, teamId, cancellationToken))
                rulesInTemplates.Add(new TeamRuleInTemplate(part.Name, part.ProjectTemplate.Name));
        }

        return new TeamUses(
            await rules.FindRulesUsingAsync(new RuleUseQuery { Thing = RuleThing.Team, Ids = [teamId] }, cancellationToken),
            rulesInTemplates,
            uses.OrderBy(use => use.HolderName, StringComparer.CurrentCultureIgnoreCase).ThenBy(use => use.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            count - uses.Count);
    }

    public async Task AssignToNobodyAsync(long teamId, CancellationToken cancellationToken)
    {
        IQueryable<TaskTemplateTask> tasks = db.TaskTemplateTasks.IgnoreQueryFilters().Where(task => task.AssigneeTeamId == teamId);
        long[] projectIds = await tasks.Where(task => task.TaskTemplate.ProjectId != null).Select(task => task.TaskTemplate.ProjectId!.Value).Distinct().ToArrayAsync(cancellationToken);
        await changes.UpdateInBulkAsync(new BulkUpdate<TaskTemplateTask>(tasks, set => set
            .SetProperty(task => task.AssigneeKind, TemplateAssigneeKind.Nobody)
            .SetProperty(task => task.AssigneeId, (long?)null)
            .SetProperty(task => task.AssigneeTeamId, (long?)null), projectIds.Select(id => new LiveItem(LiveItemKind.Project, id)).ToList()), cancellationToken);
        foreach (Form form in await db.Forms.IgnoreQueryFilters().Include(form => form.Project).Where(form => form.IntakeTeamId == teamId).ToListAsync(cancellationToken))
        {
            form.SendTo(FormTarget.NOBODY, form.Project.TeamId);
            activity.Record(form.ProjectId, new ProjectActivityChange(ProjectActivityKind.FormTargetChanged) { FromLabelOrName = form.Name });
        }

        foreach (ProjectTemplatePart part in await db.ProjectTemplateParts.Where(part => part.Kind == ProjectTemplatePartKind.Form).ToListAsync(cancellationToken))
        {
            FormContentForm content = part.Read<FormContentForm>();
            if (content.Target.TeamId != teamId)
                continue;

            content.Target = FormTarget.NOBODY;
            part.Save(new ProjectTemplatePartSave(content.ToPartContent(), session.RequirePersonId(), clock.GetUtcNow()));
        }
    }
}
