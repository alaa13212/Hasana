using Hasana.Application.Goals;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Goals;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Goals;

internal sealed class GoalStandings(HasanaDbContext db, ICurrentSession session, TimeProvider clock) : IGoalStandings
{
    public async Task<GoalStanding?> ReadAsync(Goal goal, CancellationToken cancellationToken)
    {
        if (goal.ClosingUpdateId is { } closingId && await db.GoalStatusUpdates.AsNoTracking().SingleOrDefaultAsync(update => update.Id == closingId, cancellationToken) is { } closing)
            return closing.Progress;

        if (!goal.Measure.IsMeasured)
            return null;

        decimal? latest = await db.GoalValues.Where(value => value.GoalId == goal.Id && value.Line == goal.Line)
            .OrderByDescending(value => value.At).ThenByDescending(value => value.Id).Select(value => (decimal?)value.Number).FirstOrDefaultAsync(cancellationToken);
        return new GoalStanding(goal.Measure, latest ?? goal.Measure.Start);
    }

    public GoalStanding SetValue(Goal goal, GoalValueForm form)
    {
        RequireLine(goal, form.Line);
        if (!goal.Measure.IsMeasured)
            throw new RefusedException(Refusal.GoalMeasureChanged);

        decimal number = form.Number!.Value;
        db.GoalValues.Add(new GoalValue
        {
            GoalId = goal.Id,
            Line = goal.Line,
            Kind = goal.Measure.Kind,
            Unit = goal.Measure.Unit,
            Number = number,
            PersonId = session.RequirePersonId(),
            At = clock.GetUtcNow(),
        });
        return new GoalStanding(goal.Measure, number);
    }

    public void RequireLine(Goal goal, int line)
    {
        if (goal.Line != line)
            throw new RefusedException(Refusal.GoalMeasureChanged);
    }
}
