using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Undo;

namespace Hasana.Server.Client.Extensions;

/// <summary>Status changes a person makes on a screen, each offering Undo when the server gives a token for it, or telling of the next copy completing it made.</summary>
public static class UndoableStatusExtensions
{
    /// <summary>Moves a task to the status <paramref name="request" /> asks for.</summary>
    public static Task SetStatusAsync(this IUndoOffers offers, ITaskService tasks, StatusRequest request)
    {
        TaskStatusForm form = new() { TaskId = request.TaskId, Status = request.Status, IsNoticeHeld = true };
        return offers.OfferAsync(request.IsUndoable ? UndoOffer.OfStatus(request.Name, StatusChangeResult.Expected(request.Status, request.Before)) : null, SendAsync());

        async Task<UndoOffer?> SendAsync()
        {
            if (request.ConfirmAsync is { } confirm && !await confirm())
                return null;

            StatusChangeResult changed = await tasks.SetStatusAsync(form, CancellationToken.None);
            return changed.UndoToken is null && changed is not { Status: WorkStatus.Done, NextCopy: not null } ? null : UndoOffer.OfStatus(request.Name, changed);
        }
    }
}
