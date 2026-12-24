using Hasana.Application.Jobs;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.MyWork;

/// <summary>Deletes a removed My Tasks section once it can no longer be put back, leaving its tasks in Recently assigned.</summary>
internal sealed class MyTaskSectionExpiryHandler(HasanaDbContext db, TimeProvider clock) : IJobHandler<MyTaskSectionExpiry>
{
    public async Task HandleAsync(MyTaskSectionExpiry job, CancellationToken cancellationToken)
    {
        long? personId = await db.MyTaskSections.Where(section => section.Id == job.SectionId).Select(section => (long?)section.PersonId).SingleOrDefaultAsync(cancellationToken);
        if (personId is { } keeperId)
            await db.ChangeHoldingPersonAsync(keeperId, () => DeleteAsync(job.SectionId, cancellationToken));
    }

    private async Task DeleteAsync(long sectionId, CancellationToken cancellationToken)
    {
        MyTaskSection? section = await db.MyTaskSections.SingleOrDefaultAsync(section => section.Id == sectionId, cancellationToken);
        if (section?.RemovedAt is null || section.CanRestore(clock.GetUtcNow()))
            return;

        foreach (MyTaskPlace place in await db.MyTaskPlaces.Where(place => place.SectionId == sectionId).ToListAsync(cancellationToken))
            place.PutIn(null);

        db.MyTaskSections.Remove(section);
        await db.SaveChangesAsync(cancellationToken);
    }
}
