using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Forms;

internal sealed class FormAccess(HasanaDbContext db, IProjectAccess projects, ICurrentSession session) : IFormAccess
{
    public async Task<long> FindProjectIdAsync(long formId, CancellationToken cancellationToken) =>
        await db.Forms.Where(form => form.Id == formId).Select(form => (long?)form.ProjectId).SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.UnknownForm);

    public async Task<Project> ReadProjectAsync(long projectId, CancellationToken cancellationToken)
    {
        Task<Project> read = projects.RequireReadAsync(projectId, cancellationToken);
        await read.RefuseUnknownProjectAsAsync(Refusal.UnknownForm);
        return await read;
    }

    public async Task<bool> CanChangeAsync(Project project, CancellationToken cancellationToken) =>
        !session.IsAgent && await projects.CanDispatchAsync(project.TeamId, cancellationToken);

    public async Task RequireChangeAsync(Project project, CancellationToken cancellationToken)
    {
        if (!await CanChangeAsync(project, cancellationToken))
            throw new RefusedException(Refusal.FormChangeNotAllowed);
    }

    public async Task RequireChangeAsync(long formId, CancellationToken cancellationToken) =>
        await RequireChangeAsync(await ReadProjectAsync(await FindProjectIdAsync(formId, cancellationToken), cancellationToken), cancellationToken);
}
