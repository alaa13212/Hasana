using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.TaskTemplates;

internal sealed class TaskTemplateAccess(HasanaDbContext db, IProjectAccess projects, IVisibility visibility, ICurrentSession session) : ITaskTemplateAccess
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
        await projects.RequireWorkOnProjectAsync(await FindProjectIdAsync(templateId, cancellationToken), cancellationToken);
    }

    public async Task<long> FindProjectIdAsync(long templateId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.Projects.Where(scope.Projects).Where(project => db.TaskTemplates.Any(template => template.Id == templateId && template.ProjectId == project.Id))
                   .Select(project => (long?)project.Id).SingleOrDefaultAsync(cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownTaskTemplate);
    }
}
