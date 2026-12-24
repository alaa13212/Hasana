using Hasana.Domain.Activity;
using Hasana.Domain.Goals;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Goals;

internal sealed class GoalActivityLog(HasanaDbContext db, IChangeActor actor, TimeProvider clock) : IGoalActivityLog
{
    public void Record(GoalActivity entry) => Add(entry, actor.RequireMaker());

    public void RecordByHasana(GoalActivity entry) => Add(entry, Maker.HASANA);

    public async Task RecordDescriptionAsync(GoalDescriptionEdit edit, CancellationToken cancellationToken)
    {
        IQueryable<GoalActivity> changes = db.GoalActivities.Where(entry => entry.GoalId == edit.GoalId && entry.Kind == GoalActivityKind.DescriptionChanged);
        GoalActivity? latest = await changes.Include(entry => entry.Revision).OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.Id).FirstOrDefaultAsync(cancellationToken);
        switch (DescriptionFolds.Apply(latest, new DescriptionEditBy(actor.RequireMaker(), clock.GetUtcNow(), edit.Before, edit.After)))
        {
            case DescriptionFold.Cancelled:
                db.GoalActivities.Remove(latest!);
                break;
            case DescriptionFold.Separate:
                Record(new GoalActivity { GoalId = edit.GoalId, Kind = GoalActivityKind.DescriptionChanged, Revision = new GoalDescriptionRevision { Before = edit.Before, After = edit.After } });
                break;
        }
    }

    private void Add(GoalActivity entry, Maker maker)
    {
        entry.ActorId = maker.PersonId;
        entry.ActorKind = maker.Kind;
        entry.At = clock.GetUtcNow();
        db.GoalActivities.Add(entry);
    }
}
