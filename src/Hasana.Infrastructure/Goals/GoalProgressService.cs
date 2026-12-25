using Hasana.Application.Goals;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Goals;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Goals;

internal sealed class GoalProgressService(HasanaDbContext db, IGoalAccess access, IGoalStandings standings, IGoalActivityLog activity, TimeProvider clock) : IGoalProgressService
{
    public async Task<GoalProgress> GetProgressAsync(long goalId, CancellationToken cancellationToken)
    {
        Goal goal = await access.RequireReadAsync(goalId, cancellationToken);
        List<GoalValue> values = await db.GoalValues.AsNoTracking().Include(value => value.Person).Where(value => value.GoalId == goalId)
            .OrderBy(value => value.At).ThenBy(value => value.Id).ToListAsync(cancellationToken);
        DateTimeOffset at = await db.GoalStatusUpdates.Where(update => update.Id == goal.ClosingUpdateId).Select(update => (DateTimeOffset?)update.PostedAt).SingleOrDefaultAsync(cancellationToken) ?? clock.GetUtcNow();
        return GoalProgress.From(goal, new GoalProgressReadout(values, await standings.ReadAsync(goal, cancellationToken), at, !goal.IsClosed && await access.CanReportAsync(goal, cancellationToken)));
    }

    public async Task SetMeasureAsync(GoalMeasureForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        GoalMeasure measure = form.ToMeasure();
        await access.ChangeOpenAsync(form.GoalId, goal =>
        {
            standings.RequireLine(goal, form.Line);
            if (goal.Measure != form.Seen)
                throw new RefusedException(Refusal.GoalMeasureChanged);

            if (goal.Measure == measure)
                return Task.CompletedTask;

            activity.Record(new GoalActivity { GoalId = goal.Id, Kind = GoalActivityKind.MeasureChanged, FromMeasure = goal.Measure, ToMeasure = measure });
            goal.MeasureBy(measure, clock.GetUtcNow());
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public async Task SetValueAsync(GoalValueForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.ChangeValuesAsync(form.GoalId, goal =>
        {
            standings.SetValue(goal, form);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public Task RemoveValueAsync(long goalId, long valueId, CancellationToken cancellationToken) =>
        access.ChangeValuesAsync(goalId, async goal =>
        {
            GoalValue value = await db.GoalValues.SingleOrDefaultAsync(candidate => candidate.Id == valueId && candidate.GoalId == goal.Id && candidate.PersonId != null, cancellationToken)
                              ?? throw new RefusedException(Refusal.UnknownGoalValue);
            db.GoalValues.Remove(value);
        }, cancellationToken);
}
