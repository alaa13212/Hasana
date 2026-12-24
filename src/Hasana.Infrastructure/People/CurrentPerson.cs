using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Infrastructure.People;

/// <summary>The person the current request's session belongs to.</summary>
internal sealed class CurrentPerson(HasanaDbContext db, ICurrentSession session) : ICurrentPerson
{
    public Task<bool> IsWorkspaceAdminAsync(CancellationToken cancellationToken) => AsWorkspaceAdmin().AnyAsync(cancellationToken);

    public Task<Person> GetWorkspaceAdminAsync(CancellationToken cancellationToken) => GetWorkspaceAdminAsync(Refusal.NotWorkspaceAdmin, cancellationToken);

    public async Task<Person> GetWorkspaceAdminAsync(Refusal refusal, CancellationToken cancellationToken) =>
        await AsWorkspaceAdmin().SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(refusal);

    public Task SaveAsWorkspaceAdminAsync(CancellationToken cancellationToken) => SaveAsWorkspaceAdminAsync(Refusal.NotWorkspaceAdmin, cancellationToken);

    public async Task SaveAsWorkspaceAdminAsync(Refusal refusal, CancellationToken cancellationToken)
    {
        await using IDbContextTransaction? transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        await db.HoldPersonSharedAsync(session.RequirePersonId(), cancellationToken);
        if (!await IsWorkspaceAdminAsync(cancellationToken))
            throw new RefusedException(refusal);

        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>The session's person while they are an active workspace admin, and nobody otherwise.</summary>
    private IQueryable<Person> AsWorkspaceAdmin()
    {
        long? id = session.PersonId;
        return db.People.Where(Person.IS_ACTIVE_WORKSPACE_ADMIN).Where(person => person.Id == id);
    }
}
