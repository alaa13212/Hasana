using Hasana.Application.Goals;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Goals;

internal sealed class GoalStandings(HasanaDbContext db, IGoalTrees trees, ICurrentSession session, TimeProvider clock) : IGoalStandings
{
    public async Task<GoalStanding?> ReadAsync(Goal goal, CancellationToken cancellationToken) => (await trees.ReadAsync([goal.Id], cancellationToken)).StandingOf(goal.Id);

    public GoalStanding SetValue(Goal goal, GoalValueForm form)
    {
        RequireLine(goal, form.Line);
        if (!goal.Measure.Kind.IsByHand())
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
