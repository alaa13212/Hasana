using Hasana.Application.Activity;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Activity;

internal sealed class TaskVisitService(HasanaDbContext db, ITaskAccess tasks, ICurrentSession session, TimeProvider clock) : ITaskVisitService
{
    public async Task<TaskVisitView> VisitAsync(TaskVisitForm form, CancellationToken cancellationToken)
    {
        await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        if (session.IsAgent)
            return TaskVisitView.NONE;

        long callerId = session.RequirePersonId();
        DateTimeOffset? before = await db.TaskVisits.Where(visit => visit.PersonId == callerId && visit.TaskId == form.TaskId).Select(visit => (DateTimeOffset?)visit.SeenUntil).SingleOrDefaultAsync(cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset? seenUntil = form.SeenUntil < now ? form.SeenUntil.Value.ToUniversalTime() : now;
        if (form.SeenUntil is not null && (before is null || before < seenUntil))
        {
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO task_visits (person_id, task_id, seen_until) SELECT {callerId}, id, {seenUntil} FROM tasks WHERE id = {form.TaskId} FOR KEY SHARE
                ON CONFLICT (person_id, task_id) DO UPDATE SET seen_until = GREATEST(task_visits.seen_until, excluded.seen_until)
                """, cancellationToken);
        }

        return TaskVisitView.Of(before);
    }
}
