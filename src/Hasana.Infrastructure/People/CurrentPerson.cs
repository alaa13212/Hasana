using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.People;

/// <summary>The person the current request's session belongs to.</summary>
internal sealed class CurrentPerson(HasanaDbContext db, ICurrentSession session) : ICurrentPerson
{
    public async Task<bool> IsWorkspaceAdminAsync(CancellationToken cancellationToken)
    {
        long? id = session.PersonId;
        return id is not null && await db.People.AnyAsync(person => person.Id == id && person.IsWorkspaceAdmin, cancellationToken);
    }

    /// <summary>The session's person when they are a workspace admin; otherwise refuses with <see cref="Refusal.NotWorkspaceAdmin" />.</summary>
    public async Task<Person> GetWorkspaceAdminAsync(CancellationToken cancellationToken)
    {
        long? id = session.PersonId;
        Person? person = id is null ? null : await db.People.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (person is not { IsWorkspaceAdmin: true })
            throw new RefusedException(Refusal.NotWorkspaceAdmin);

        return person;
    }
}
