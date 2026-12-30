using Hasana.Application.DailyRoutines;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.DailyRoutines;

internal sealed class TodaysUpdateService(HasanaDbContext db, IDailyRoutineKeeper keeper, IVisibility visibility, ICurrentSession session) : ITodaysUpdateService
{
    public async Task<TodaysUpdateView> GetAsync(CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        DailyRoutineStanding standing = await keeper.ReadStandingAsync(personId, cancellationToken);
        if (await db.TodaysUpdates.AsNoTracking().SingleOrDefaultAsync(update => update.PersonId == personId && update.Day == standing.Today, cancellationToken) is { } saved)
            return TodaysUpdateView.From(saved, canChange: standing.HasUpdateStep);

        if (!standing.HasUpdateStep)
            return TodaysUpdateView.None(standing.Today, standing.BeginsIn);

        return standing.IsSkipped ? TodaysUpdateView.Skipped(standing.Today) : TodaysUpdateView.ToWrite(standing.Today, await ReadDueNamesAsync(personId, standing.Today, cancellationToken));
    }

    public Task SaveAsync(TodaysUpdateForm form, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        RefusalRules.Enforce(form);
        return keeper.ChangeStandingAsync(personId, async standing =>
        {
            TodaysUpdate? last = await db.TodaysUpdates.SingleOrDefaultAsync(update => update.PersonId == personId, cancellationToken);
            bool isSaved = last?.Day == standing.Today;
            if (form.Day != standing.Today || !standing.HasUpdateStep || (standing.IsSkipped && !isSaved))
                throw new RefusedException(Refusal.TodaysUpdateClosed);

            last ??= db.TodaysUpdates.Add(new TodaysUpdate { PersonId = personId }).Entity;
            (last.Day, last.Text) = (standing.Today, form.Text);
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    /// <summary>The names of the open tasks of the person with <paramref name="personId" /> due on <paramref name="today" />, as their Today strip lists them.</summary>
    private async Task<IReadOnlyList<string>> ReadDueNamesAsync(long personId, DateOnly today, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.Tasks.Where(scope.Tasks)
            .Where(task => task.AssigneeId == personId && task.ClosedAt == null && task.DueDate == today && !db.OpenDueDatePauses.Any(pause => pause.TaskId == task.Id))
            .OrderBy(task => task.Id).Select(task => task.Name).Take(TodaysUpdate.MAX_BEGUN_TASKS).ToListAsync(cancellationToken);
    }
}
