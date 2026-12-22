using Hasana.Application.Intake;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Undo;

namespace Hasana.Server.Client.Extensions;

/// <summary>Status changes a person makes on a screen, each offering Undo when the server gives a token for it.</summary>
public static class UndoableStatusExtensions
{
    /// <summary>Moves a task to the status <paramref name="request" /> asks for.</summary>
    public static async Task SetStatusAsync(this IUndoOffers offers, ITaskService tasks, StatusRequest request)
    {
        TaskStatusForm form = new() { TaskId = request.TaskId, Status = request.Status, IsNoticeHeld = true };
        offers.OfferStatus(request.Name, await tasks.SetStatusAsync(form, CancellationToken.None));
    }

    /// <summary>Declines a task in triage as <paramref name="decline" /> asks.</summary>
    public static async Task DeclineAsync(this IUndoOffers offers, IIntakeService intake, TaskDecline decline)
    {
        decline.Form.IsNoticeHeld = true;
        offers.OfferStatus(decline.TaskName, await intake.DeclineAsync(decline.Form, CancellationToken.None));
    }

    /// <summary>Offers to undo <paramref name="change" /> of the task named <paramref name="taskName" />, unless it offers no Undo.</summary>
    private static void OfferStatus(this IUndoOffers offers, string taskName, StatusChangeResult change)
    {
        if (change.UndoToken is not null)
            offers.Offer(UndoOffer.OfStatus(taskName, change));
    }
}
