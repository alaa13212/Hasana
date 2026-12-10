using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.People;

internal sealed class PersonService(HasanaDbContext db, ICurrentPerson currentPerson, TimeProvider clock) : IPersonService
{
    public async Task<IReadOnlyList<ListedPerson>> ListAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return await db.People.AsNoTracking()
            .OrderBy(person => person.Name)
            .ThenBy(person => person.Id)
            .Select(person => new ListedPerson(person.Id, person.Name, person.Email, person.IsWorkspaceAdmin, person.DeactivatedAt != null))
            .ToListAsync(cancellationToken);
    }

    public async Task DeactivateAsync(long personId, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        if (admin.Id == personId)
            throw new RefusedException(Refusal.CannotDeactivateYourself);

        Person person = await db.People.SingleOrDefaultAsync(candidate => candidate.Id == personId, cancellationToken)
                        ?? throw new RefusedException(Refusal.UnknownPerson);
        person.DeactivatedAt ??= clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
    }
}
