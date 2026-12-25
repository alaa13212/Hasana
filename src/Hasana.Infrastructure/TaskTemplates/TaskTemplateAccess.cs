using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.ProjectTemplates;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.TaskTemplates;

internal sealed class TaskTemplateAccess(HasanaDbContext db, IProjectAccess projects, IProjectTemplateAccess projectTemplates, IVisibility visibility, ICurrentSession session) : ITaskTemplateAccess
{
    public async Task<bool> CanChangeAsync(Project project, CancellationToken cancellationToken) =>
        !session.IsAgent && await projects.CanWorkAsync(project.TeamId, cancellationToken);

    public void RequirePerson()
    {
        if (session.IsAgent)
            throw new RefusedException(Refusal.TaskTemplateChangeNotForAgents);
    }

    public async Task RequireChangeAsync(long templateId, CancellationToken cancellationToken)
    {
        RequirePerson();
        TaskTemplateHome home = await FindHomeAsync(templateId, cancellationToken);
        if (home.ProjectId is { } projectId)
        {
            await projects.RequireWorkOnProjectAsync(projectId, cancellationToken);
            return;
        }

        ProjectTemplate template = await projectTemplates.RequireReadAsync(db.ProjectTemplates, home.ProjectTemplateId!.Value, cancellationToken);
        if (!await projectTemplates.CanChangePartsAsync(template.TeamId, cancellationToken))
            throw new RefusedException(Refusal.ProjectTemplateChangeNotAllowed);
    }

    public async Task<TaskTemplateHome> FindHomeAsync(long templateId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        long? projectTemplateId = await db.ProjectTemplates.Where(scope.ProjectTemplates).Where(holder => holder.TaskTemplates.Any(template => template.Id == templateId))
            .Select(holder => (long?)holder.Id).SingleOrDefaultAsync(cancellationToken);
        return projectTemplateId is null ? new TaskTemplateHome(await FindProjectIdAsync(templateId, cancellationToken), null) : new TaskTemplateHome(null, projectTemplateId);
    }

    public async Task<long> FindProjectIdAsync(long templateId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.Projects.Where(scope.Projects).Where(project => db.TaskTemplates.Any(template => template.Id == templateId && template.ProjectId == project.Id))
                   .Select(project => (long?)project.Id).SingleOrDefaultAsync(cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownTaskTemplate);
    }
}
