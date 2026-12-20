using Hasana.Domain.Projects;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Projects;

/// <summary>Tells the Project owner and the owning team's lead once when an open Delivery project passes its Target finish.</summary>
internal sealed class PastTargetFinishWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<PastTargetFinishWorker> logger) : PeriodicWorkerBase(scopes, clock, logger)
{
    private readonly TimeProvider _clock = clock;

    protected override async Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        HasanaDbContext db = services.GetRequiredService<HasanaDbContext>();
        if (await db.FindCalendarAsync(_clock, cancellationToken) is not { } calendar)
            return;

        IWorkChanges changes = services.GetRequiredService<IWorkChanges>();
        IPastTargetFinishes pastTargetFinishes = services.GetRequiredService<IPastTargetFinishes>();
        IQueryable<long> passedIds = db.Projects.AsNoTracking().Where(Project.PastTargetFinishNewsOn(calendar.Today)).Select(project => project.Id);
        await ForEachIdAsync(passedIds, projectId => changes.ChangeOnProjectAsync(projectId, async () =>
            await pastTargetFinishes.TellIfPassedAsync(await db.Projects.SingleAsync(project => project.Id == projectId, cancellationToken), cancellationToken), cancellationToken), cancellationToken);
    }
}
