using Hasana.Application.SignIn;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Activity;

internal sealed class ActivityLog(HasanaDbContext db, ICurrentSession session, TimeProvider clock) : IActivityLog
{
    public void Record(TaskItem task, ActivityChange change) => db.TaskActivities.Add(Entry(change, entry => entry.Task = task));

    public void RecordAll(IEnumerable<long> taskIds, ActivityChange change) =>
        db.TaskActivities.AddRange(taskIds.Select(taskId => Entry(change, entry => entry.TaskId = taskId)));

    private TaskActivity Entry(ActivityChange change, Action<TaskActivity> place)
    {
        TaskActivity entry = new()
        {
            ActorId = session.RequirePersonId(),
            IsByAgent = session.IsAgent,
            At = clock.GetUtcNow(),
            Kind = change.Kind,
            From = change.From,
            To = change.To,
            TargetId = change.TargetId,
            Reason = change.Reason,
        };
        place(entry);
        return entry;
    }
}
