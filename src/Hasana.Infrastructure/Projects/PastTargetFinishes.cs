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

    private async Task TellAsync(Project project, long? changedById, CancellationToken cancellationToken)
    {
        if (await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar || !Project.HasPastTargetFinishNewsOn(calendar.Today).Compile()(project))
            return;

        project.PastTargetFinishToldFor = project.TargetFinish;
        await notices.ProducePastTargetFinishAsync(project, changedById, cancellationToken);
    }
}
