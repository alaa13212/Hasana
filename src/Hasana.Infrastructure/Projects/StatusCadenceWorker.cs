using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Projects;

/// <summary>Reminds whoever owes a Delivery project's Status update on its due day, and tells the owning team's leaders once when it goes late.</summary>
internal sealed class StatusCadenceWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<StatusCadenceWorker> logger) : PeriodicWorkerBase(scopes, clock, logger)
{
    private readonly TimeProvider _clock = clock;

    protected override async Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        HasanaDbContext db = services.GetRequiredService<HasanaDbContext>();
        if (await db.FindCalendarAsync(_clock, cancellationToken) is not { } calendar)
            return;

        IStatusOwings owings = services.GetRequiredService<IStatusOwings>();
        long[] projectIds = (await owings.ReadAsync(db.Projects.AsNoTracking(), calendar, cancellationToken)).Where(IsNews).Select(owing => owing.Project.Id).ToArray();
        IWorkChanges changes = services.GetRequiredService<IWorkChanges>();
        INoticeProducer notices = services.GetRequiredService<INoticeProducer>();
        foreach (long projectId in projectIds)
        {
            await changes.ChangeProjectsAsync([projectId], async () =>
            {
                if (await owings.ReadAsync(db.Projects.Where(project => project.Id == projectId), calendar, cancellationToken) is not [{ } owing] || !IsNews(owing))
                    return;

                if (owing.Owing.IsLate)
                {
                    owing.Project.StatusLateToldFor = owing.Owing.DueDate;
                    await notices.ProduceStatusLateAsync(owing.Project, cancellationToken);
                    return;
                }

                owing.Project.StatusRemindedFor = owing.Owing.DueDate;
                await notices.ProduceStatusUpdateDueAsync(owing.Project, cancellationToken);
            }, cancellationToken);
        }
    }

    /// <summary>Whether nobody was told yet: of a late update since the latest update or cadence change, or of the update due today.</summary>
    private static bool IsNews(ProjectOwing owing) =>
        owing.Owing.IsLate ? !(owing.Project.StatusLateToldFor >= owing.Owing.Since) : owing.Project.StatusRemindedFor != owing.Owing.DueDate;
}
