using Hasana.Application.Goals;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Goals;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Goals;

internal sealed class GoalProgressService(HasanaDbContext db, IGoalAccess access, IGoalActivityLog activity, ICurrentSession session, TimeProvider clock) : IGoalProgressService
{
    public async Task<GoalProgress> GetProgressAsync(long goalId, CancellationToken cancellationToken)
    {
        Goal goal = await access.RequireReadAsync(goalId, cancellationToken);
        List<GoalValue> values = await db.GoalValues.AsNoTracking().Include(value => value.Person).Where(value => value.GoalId == goalId)
            .OrderBy(value => value.At).ThenBy(value => value.Id).ToListAsync(cancellationToken);
        return GoalProgress.From(goal, new GoalProgressReadout(values, await access.CanSetValuesAsync(goal, cancellationToken)));
    }

    public async Task SetMeasureAsync(GoalMeasureForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        GoalMeasure measure = form.ToMeasure();
        await access.ChangeAsync(form.GoalId, goal =>
        {
            RequireLine(goal, form.Line);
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
            RequireLine(goal, form.Line);
            if (!goal.Measure.IsMeasured)
                throw new RefusedException(Refusal.GoalMeasureChanged);

            db.GoalValues.Add(new GoalValue
            {
                GoalId = goal.Id,
                Line = goal.Line,
                Kind = goal.Measure.Kind,
                Unit = goal.Measure.Unit,
                Number = form.Number!.Value,
                PersonId = session.RequirePersonId(),
                At = clock.GetUtcNow(),
            });
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public Task RemoveValueAsync(long goalId, long valueId, CancellationToken cancellationToken) =>
        access.ChangeValuesAsync(goalId, async goal =>
        {
            GoalValue value = await db.GoalValues.SingleOrDefaultAsync(candidate => candidate.Id == valueId && candidate.GoalId == goal.Id, cancellationToken)
                              ?? throw new RefusedException(Refusal.UnknownGoalValue);
            db.GoalValues.Remove(value);
        }, cancellationToken);

    /// <summary>Refuses once <paramref name="line" /> is no longer the goal's progress line.</summary>
    private static void RequireLine(Goal goal, int line)
    {
        if (goal.Line != line)
            throw new RefusedException(Refusal.GoalMeasureChanged);
    }
}
