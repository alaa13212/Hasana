using Hasana.Domain.Projects;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Projects;

/// <summary>Reminds whoever owes a Delivery project's Status update at eight in the morning of each due day, and tells the owning team's leaders once when it goes late.</summary>
internal sealed class StatusCadenceWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<StatusCadenceWorker> logger) : PeriodicWorkerBase(scopes, clock, logger)
{
    private static readonly TimeOnly REMINDER_TIME = new(8, 0);

    private readonly TimeProvider _clock = clock;

    protected override async Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        HasanaDbContext db = services.GetRequiredService<HasanaDbContext>();
        if (await db.FindCalendarAsync(_clock, cancellationToken) is not { } calendar)
            return;

        DateOnly today = calendar.Today;
        DateOnly? remindFor = calendar.TimeOfDay >= REMINDER_TIME ? today : null;
        IStatusOwings owings = services.GetRequiredService<IStatusOwings>();
        IWorkChanges changes = services.GetRequiredService<IWorkChanges>();
        INoticeProducer notices = services.GetRequiredService<INoticeProducer>();
        IQueryable<Project> unreminded = db.Projects.AsNoTracking().Where(project => project.StatusRemindedFor != today);
        for (long? after = 0; after is { } afterId;)
        {
            StatusOwingPage page = await owings.ReadPageAsync(unreminded.Where(project => project.Id > afterId), calendar, cancellationToken);
            foreach (long projectId in page.Owing.Where(owing => IsNews(owing, remindFor)).Select(owing => owing.Project.Id))
            {
                await changes.ChangeProjectRowAsync(projectId, async () =>
                {
                    if (await owings.ReadAsync(db.Projects.AsNoTracking().Where(project => project.Id == projectId), calendar, cancellationToken) is not [{ } owing])
                        return;

                    Project project = await db.Projects.SingleAsync(item => item.Id == projectId, cancellationToken);
                    if (IsDueNews(owing, remindFor))
                    {
                        project.StatusRemindedFor = remindFor;
                        await notices.ProduceStatusUpdateDueAsync(project, cancellationToken);
                    }

                    if (IsLateNews(owing))
                    {
                        project.StatusLateToldFor = owing.Owing.DueDate;
                        await notices.ProduceStatusLateAsync(project, cancellationToken);
                    }
                }, cancellationToken);
            }

            after = page.NextAfter;
        }
    }

    private static bool IsNews(ProjectOwing owing, DateOnly? remindFor) => IsDueNews(owing, remindFor) || IsLateNews(owing);

    /// <summary>Whether it is reminder time, null before it, on a due day nobody was reminded of yet.</summary>
    private static bool IsDueNews(ProjectOwing owing, DateOnly? remindFor) => remindFor is { } today && owing.Owing.IsDueToday && owing.Project.RemindedFor != today;

    /// <summary>Whether nobody was told yet of a late update since the latest update or cadence change.</summary>
    private static bool IsLateNews(ProjectOwing owing) => owing.Owing.IsLate && !(owing.Project.LateToldFor >= owing.Owing.Since);
}
