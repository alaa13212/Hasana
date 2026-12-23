using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;

namespace Hasana.Infrastructure.Projects;

internal sealed class PastTargetFinishes(HasanaDbContext db, INoticeProducer notices, IChangeActor actor, TimeProvider clock) : IPastTargetFinishes
{
    public Task TellIfChangedPastAsync(Project project, CancellationToken cancellationToken) => TellAsync(project, actor.RequirePersonId(), cancellationToken);

    public Task TellIfPassedAsync(Project project, CancellationToken cancellationToken) => TellAsync(project, changedById: null, cancellationToken);

    public async Task<bool> TakeNewsAsync(Project project, CancellationToken cancellationToken)
    {
        if (await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar || !project.HasPastTargetFinishNewsOn(calendar.Today))
            return false;

        project.PastTargetFinishToldFor = project.TargetFinish;
        return true;
    }

    private async Task TellAsync(Project project, long? changedById, CancellationToken cancellationToken)
    {
        if (await TakeNewsAsync(project, cancellationToken))
            await notices.ProducePastTargetFinishAsync(project, changedById, cancellationToken);
    }
}
