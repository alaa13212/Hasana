using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ExpectedDeliverables(HasanaDbContext db, IChangeActor actor) : IExpectedDeliverables
{
    public async Task<ExpectedDeliverablesView> ReadAsync(TaskItem task, CancellationToken cancellationToken)
    {
        List<ExpectedDeliverable> items = await db.ExpectedDeliverables.AsNoTracking()
            .Include(item => item.Kind).Include(item => item.Approver).Include(item => item.ApproverTeam)
            .Where(item => item.TaskId == task.Id)
            .OrderBy(item => item.Id)
            .ToListAsync(cancellationToken);
        return ExpectedDeliverablesView.From(items, await FindBarAsync(task, cancellationToken) is null);
    }

    public async Task<Refusal?> FindBarAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (!await IsAskingAsync(task, cancellationToken))
            return Refusal.ExpectedDeliverableChangeNotAllowed;

        return task.IsClosed ? Refusal.ClosedTaskExpectedNotChanged : null;
    }

    private async Task<bool> IsAskingAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (actor.PersonId is not { } personId)
            return false;

        if ((await actor.RightsInAsync(task.AssigningTeamId, cancellationToken)).Has(TeamRight.Dispatch))
            return true;

        List<HandOff> handOffs = await db.HandOffs.AsNoTracking().Where(handOff => handOff.TaskId == task.Id).ToListAsync(cancellationToken);
        return task.AskingPersonIds(handOffs, await db.CreatorIdsOf(task.Id).FirstOrDefaultAsync(cancellationToken)).Contains(personId);
    }
}
