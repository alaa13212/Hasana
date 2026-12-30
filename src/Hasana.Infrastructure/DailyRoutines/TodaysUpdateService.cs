using Hasana.Application.DailyRoutines;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.DailyRoutines;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.DailyRoutines;

internal sealed class TodaysUpdateService(HasanaDbContext db, IDailyRoutineKeeper keeper, ICurrentSession session) : ITodaysUpdateService
{
    public async Task<TodaysUpdateView> GetAsync(CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        TodaysUpdateStep step = await keeper.ReadUpdateStepAsync(personId, cancellationToken);
        if (await db.TodaysUpdates.AsNoTracking().SingleOrDefaultAsync(update => update.PersonId == personId && update.Day == step.Today, cancellationToken) is { } saved)
            return step.IsOn ? TodaysUpdateView.Saved(saved) : TodaysUpdateView.ReadOnly(saved, step.BeginsIn);

        if (!step.IsOn)
            return TodaysUpdateView.None(step.Today, step.BeginsIn);

        return step.IsSkipped ? TodaysUpdateView.Skipped(step.Today) : TodaysUpdateView.ToWrite(step.Today, await ReadDueNamesAsync(personId, step.Today, cancellationToken));
    }

    public Task SaveAsync(TodaysUpdateForm form, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        RefusalRules.Enforce(form);
        return keeper.ChangeHoldingUpdateStepAsync(personId, async step =>
        {
            TodaysUpdate? last = await db.TodaysUpdates.SingleOrDefaultAsync(update => update.PersonId == personId, cancellationToken);
            bool isSaved = last?.Day == step.Today;
            if (form.Day != step.Today || !step.IsOn || (step.IsSkipped && !isSaved))
                throw new RefusedException(Refusal.TodaysUpdateClosed);

            if (isSaved && last!.Text != form.Over && last.Text != form.Text)
                throw new RefusedException(Refusal.TodaysUpdateSavedMeanwhile);

            last ??= db.TodaysUpdates.Add(new TodaysUpdate { PersonId = personId }).Entity;
            (last.Day, last.Text) = (step.Today, form.Text);
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    /// <summary>The names of the open tasks of the person with <paramref name="personId" /> due on <paramref name="today" />, as their Today strip lists them.</summary>
    private async Task<IReadOnlyList<string>> ReadDueNamesAsync(long personId, DateOnly today, CancellationToken cancellationToken) =>
        await db.TasksOnTodayStripOf(personId, today).Where(task => task.DueDate == today)
            .OrderBy(task => task.Id).Select(task => task.Name).Take(TodaysUpdate.MAX_BEGUN_TASKS).ToListAsync(cancellationToken);
}
