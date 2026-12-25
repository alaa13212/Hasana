using Hasana.Application.Appreciations;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Appreciations;

internal sealed class AppreciationService(HasanaDbContext db, IWorkChanges changes, IChangeActor actor, TimeProvider clock) : IAppreciationService
{
    public Task GiveAppreciationAsync(AppreciationForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            long personId = RequireNotAssignee(task);
            if (await FindOwnAsync(task, cancellationToken) is not null)
                throw new RefusedException(Refusal.AlreadyAppreciated);
            if (!task.Status.IsReached())
                throw new RefusedException(Refusal.TaskNotAppreciable);

            db.Appreciations.Add(new Appreciation
            {
                TaskId = task.Id,
                PersonId = personId,
                Celebration = form.Celebration,
                GivenAt = clock.GetUtcNow(),
                ThankedPersonId = task.AssigneeId,
            });
        }, cancellationToken);
    }

    public Task ChangeAppreciationAsync(AppreciationForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            RequireNotAssignee(task);
            Appreciation own = await FindOwnAsync(task, cancellationToken) ?? throw new RefusedException(Refusal.UnknownAppreciation);
            own.Celebration = form.Celebration;
        }, cancellationToken);
    }

    public Task TakeBackAppreciationAsync(long taskId, CancellationToken cancellationToken) =>
        changes.ChangeTaskAsReaderAsync(taskId, async task =>
        {
            if (await FindOwnAsync(task, cancellationToken) is { } own)
                db.Remove(own);
        }, cancellationToken);

    /// <summary>The caller's id; refuses with <see cref="Refusal.AppreciationByAssignee" /> when <paramref name="task" /> is theirs.</summary>
    private long RequireNotAssignee(TaskItem task)
    {
        long personId = actor.RequirePersonId();
        return task.AssigneeId == personId ? throw new RefusedException(Refusal.AppreciationByAssignee) : personId;
    }

    private Task<Appreciation?> FindOwnAsync(TaskItem task, CancellationToken cancellationToken)
    {
        long personId = actor.RequirePersonId();
        return db.Appreciations.SingleOrDefaultAsync(appreciation => appreciation.TaskId == task.Id && appreciation.PersonId == personId, cancellationToken);
    }
}
