using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.ProjectTemplates;

internal sealed class ProjectTemplateAccess(HasanaDbContext db, IWorkChanges changes, IProjectAccess projects, IVisibility visibility, ICurrentSession session, TimeProvider clock) : IProjectTemplateAccess
{
    public async Task<ProjectTemplate> RequireReadAsync(IQueryable<ProjectTemplate> templates, long templateId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await templates.Where(scope.ProjectTemplates).SingleOrDefaultAsync(template => template.Id == templateId, cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownProjectTemplate);
    }

    public Task<ProjectTemplate> ReadSetupAsync(long templateId, CancellationToken cancellationToken) =>
        RequireReadAsync(db.ProjectTemplates.AsNoTracking().WithSetup(), templateId, cancellationToken);

    public async Task<ProjectTemplate> RequireChangeAsync(IQueryable<ProjectTemplate> templates, long templateId, CancellationToken cancellationToken)
    {
        ProjectTemplate template = await RequireReadAsync(templates, templateId, cancellationToken);
        return await projects.CanWorkAsync(template.TeamId, cancellationToken) ? template : throw new RefusedException(Refusal.ProjectTemplateChangeNotAllowed);
    }

    public async Task<bool> CanChangePartsAsync(long teamId, CancellationToken cancellationToken) => !session.IsAgent && await projects.CanWorkAsync(teamId, cancellationToken);

    public Task HoldAsync(long templateId, Func<Task> decide, CancellationToken cancellationToken) =>
        db.ChangeHoldingAsync($"SELECT 1 FROM project_templates WHERE id = {templateId} FOR UPDATE", async () =>
        {
            await decide();
            await changes.SaveSoFarAsync(cancellationToken);
        });

    public Task ChangeAsync(long templateId, Func<ProjectTemplate, Task> change, CancellationToken cancellationToken) =>
        HoldAsync(templateId, async () => await change(await RequireChangeAsync(db.ProjectTemplates, templateId, cancellationToken)), cancellationToken);

    public Task ChangePartsAsync(long templateId, Func<ProjectTemplate, Task> change, CancellationToken cancellationToken) =>
        ChangeAsync(templateId, async template =>
        {
            if (session.IsAgent)
                throw new RefusedException(Refusal.ProjectTemplateChangeNotAllowed);

            await change(template);
            template.MarkDescribed(session.RequirePersonId(), clock.GetUtcNow());
        }, cancellationToken);
}
