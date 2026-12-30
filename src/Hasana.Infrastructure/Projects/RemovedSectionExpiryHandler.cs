using Hasana.Application.Jobs;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

/// <summary>Forgets a section removed from a project once it can no longer be put back, and has the Rules that name it looked over.</summary>
internal sealed class RemovedSectionExpiryHandler(HasanaDbContext db, IWorkChanges changes, IRuleChecks ruleChecks, TimeProvider clock) : IJobHandler<RemovedSectionExpiry>
{
    public async Task HandleAsync(RemovedSectionExpiry job, CancellationToken cancellationToken)
    {
        long? projectId = await db.RemovedSections.Where(section => section.Id == job.SectionId).Select(section => (long?)section.ProjectId).SingleOrDefaultAsync(cancellationToken);
        if (projectId is { } ownerId)
            await changes.ChangeOnProjectAsync(ownerId, () => ForgetAsync(job.SectionId, cancellationToken), cancellationToken);
    }

    private async Task ForgetAsync(long sectionId, CancellationToken cancellationToken)
    {
        RemovedSection? removed = await db.RemovedSections.SingleOrDefaultAsync(section => section.Id == sectionId, cancellationToken);
        if (removed?.CanRestore(clock.GetUtcNow()) != false)
            return;

        db.RemovedSections.Remove(removed);
        await ruleChecks.QueueUsersAsync(new NamedThings(RuleThing.Section, [sectionId]), cancellationToken);
    }
}
