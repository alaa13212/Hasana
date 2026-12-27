using Hasana.Application.Tasks;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Undo;

internal sealed class UndoableAssignments(ITaskService tasks, IUndoOffers offers) : IUndoableAssignments
{
    public Task AssignAsync(TaskAssignment asked)
    {
        return offers.OfferAsync(asked.AssigneeName is { Length: > 0 } name ? UndoOffer.OfAssignment(asked.TaskName, AssignmentChangeResult.Expected(name)) : null, SendAsync());

        async Task<UndoOffer?> SendAsync()
        {
            if (asked.ConfirmAsync is { } confirm && !await confirm())
                return null;

            AssignmentChangeResult assigned = await tasks.AssignTaskAsync(asked.Form, CancellationToken.None);
            return assigned.UndoToken is null ? null : UndoOffer.OfAssignment(asked.TaskName, assigned);
        }
    }
}
