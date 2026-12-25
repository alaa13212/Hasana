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

internal sealed class AppreciationService(HasanaDbContext db, IWorkChanges changes, IChangeActor actor, IGivenAppreciations appreciations, IAppreciationNotices notices, TimeProvider clock) : IAppreciationService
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

            Appreciation given = new()
            {
                TaskId = task.Id,
                PersonId = personId,
                Celebration = form.Celebration,
                GivenAt = clock.GetUtcNow(),
                ThankedPersonId = task.AssigneeId,
            };
            db.Appreciations.Add(given);
            await notices.TellAsync(given, cancellationToken);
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
            if (await FindOwnAsync(task, cancellationToken) is not { } own)
                return;

            db.Remove(own);
            await notices.WithdrawAsync(own, cancellationToken);
        }, cancellationToken);

    public async Task<IReadOnlyList<AppreciationView>> SeeAppreciationsAsync(long taskId, CancellationToken cancellationToken)
    {
        long personId = actor.RequirePersonId();
        List<AppreciationView> seen = [];
        await changes.ChangeTaskAsReaderAsync(taskId, async task =>
        {
            seen = (await appreciations.ReadAsync([task.Id], cancellationToken))[task.Id].Where(given => given.IsUnseenBy(personId)).Reverse().Select(given => AppreciationView.From(given, personId)).ToList();
            DateTimeOffset now = clock.GetUtcNow();
            foreach (Appreciation unseen in await db.Appreciations.Where(given => given.TaskId == task.Id && given.ThankedPersonId == personId && given.SeenAt == null).ToListAsync(cancellationToken))
                unseen.SeenAt = now;

            await notices.MarkSeenAsync(new ThankedPerson(task.Id, personId), cancellationToken);
        }, cancellationToken);
        return seen;
    }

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
