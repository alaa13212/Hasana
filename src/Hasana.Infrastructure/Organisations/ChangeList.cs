using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Organisations;

internal sealed class ChangeList(HasanaDbContext db, TimeProvider clock) : IChangeList
{
    public void Add(Person admin, OrganisationSettingChange change)
    {
        change.RecordAuthor(admin, clock.GetUtcNow());
        db.OrganisationSettingChanges.Add(change);
    }
}
