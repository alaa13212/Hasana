using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Projects;

/// <summary>Reminds whoever owes a Delivery project's Status update as each due day starts, and tells the owning team's leaders once when it goes late.</summary>
internal sealed class StatusCadenceWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<StatusCadenceWorker> logger) : CalendarWorkerBase(scopes, clock, logger)
{
    protected override async Task CheckAsync(IServiceProvider services, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        HasanaDbContext db = services.GetRequiredService<HasanaDbContext>();
        DateOnly today = calendar.Today;
        IStatusOwings owings = services.GetRequiredService<IStatusOwings>();
        IWorkChanges changes = services.GetRequiredService<IWorkChanges>();
        INoticeProducer notices = services.GetRequiredService<INoticeProducer>();
        IQueryable<Project> unreminded = db.Projects.AsNoTracking().Where(project => project.StatusRemindedFor != today);
        await ForEachPageAsync(afterId => owings.ReadPageAsync(unreminded.Where(project => project.Id > afterId), calendar, cancellationToken), async page =>
        {
            foreach (long projectId in page.Owing.Where(owing => IsNews(owing, today)).Select(owing => owing.Project.Id))
            {
                await changes.ChangeOnProjectAsync(projectId, async () =>
                {
                    if (await owings.ReadAsync(db.Projects.AsNoTracking().Where(project => project.Id == projectId), calendar, cancellationToken) is not [{ } owing])
                        return;

                    Project project = await db.Projects.SingleAsync(item => item.Id == projectId, cancellationToken);
                    if (IsDueNews(owing, today))
                    {
                        project.StatusRemindedFor = today;
                        await notices.ProduceStatusUpdateDueAsync(project, cancellationToken);
                    }

                    if (IsLateNews(owing))
                    {
                        project.StatusLateToldFor = owing.Owing.DueDate;
                        await notices.ProduceStatusLateAsync(project, cancellationToken);
                    }
                }, cancellationToken);
            }

            return page.NextAfter;
        });
    }

    private static bool IsNews(ProjectOwing owing, DateOnly today) => IsDueNews(owing, today) || IsLateNews(owing);

    /// <summary>Whether <paramref name="today" /> is a due day nobody was reminded of yet.</summary>
    private static bool IsDueNews(ProjectOwing owing, DateOnly today) => owing.Owing.IsDueToday && owing.Project.RemindedFor != today;

    /// <summary>Whether nobody was told yet of a late update since the latest update or cadence change.</summary>
    private static bool IsLateNews(ProjectOwing owing) => owing.Owing.IsLate && !(owing.Project.LateToldFor >= owing.Owing.Since);
}
