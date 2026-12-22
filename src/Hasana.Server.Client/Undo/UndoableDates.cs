using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Undo;

internal sealed class UndoableDates(ITaskDateService dates, IUndoOffers offers) : IUndoableDates
{
    public async Task ChangeAsync(string taskName, ChangeDatesForm change)
    {
        change.IsNoticeHeld = true;
        DateChangeResult changed = await dates.ChangeDatesAsync(change, CancellationToken.None);
        if (changed.UndoToken is not null)
            offers.Offer(UndoOffer.OfDates(taskName, changed));
    }
}
