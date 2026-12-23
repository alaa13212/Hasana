using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Undo;

internal sealed class UndoableAssignments(ITaskService tasks, IUndoOffers offers) : IUndoableAssignments
{
    public async Task AssignAsync(string taskName, AssignTaskForm form)
    {
        AssignmentChangeResult assigned = await tasks.AssignTaskAsync(form, CancellationToken.None);
        if (assigned.UndoToken is not null)
            offers.Offer(UndoOffer.OfAssignment(taskName, assigned));
    }
}
