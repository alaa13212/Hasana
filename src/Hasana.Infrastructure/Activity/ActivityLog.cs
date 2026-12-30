using Hasana.Domain.Activity;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;

namespace Hasana.Infrastructure.Activity;

internal sealed class ActivityLog(HasanaDbContext db, IChangeActor actor, TimeProvider clock) : IActivityLog
{
    public TaskActivity Record(TaskItem task, ActivityChange change)
    {
        TaskActivity entry = Entry(change, added => added.Task = task);
        db.TaskActivities.Add(entry);
        return entry;
    }

    public void RecordAll(IEnumerable<long> taskIds, ActivityChange change) =>
        db.TaskActivities.AddRange(taskIds.Select(taskId => Entry(change, entry => entry.TaskId = taskId)));

    private TaskActivity Entry(ActivityChange change, Action<TaskActivity> place)
    {
        Maker maker = actor.RequireMaker();
        TaskActivity entry = new()
        {
            ActorId = maker.PersonId,
            ActorKind = maker.Kind,
            RuleId = actor.Rule?.RuleId,
            SetOffByKind = actor.Rule?.Cause.SetOffBy.Kind,
            SetOffById = actor.Rule?.Cause.SetOffBy.PersonId,
            At = clock.GetUtcNow(),
            Kind = change.Kind,
            From = change.From,
            To = change.To,
            Replaced = change.Replaced,
            ValueKind = change.ValueKind,
            TargetId = change.TargetId,
            Reason = change.Reason,
            AssigneeId = change.AssigneeId,
            AssigneeTeamId = change.AssigneeTeamId,
        };
        place(entry);
        return entry;
    }
}
