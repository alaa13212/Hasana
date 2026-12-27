using Hasana.Application.Tasks;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Undo;

internal sealed class UndoableDates(ITaskDateService dates, IUndoOffers offers) : IUndoableDates
{
    public Task ChangeAsync(DatesChange change)
    {
        change.Form.IsNoticeHeld = true;
        return offers.OfferAsync(change.Expected is { } expected ? UndoOffer.OfDates(change.TaskName, expected) : null, SendAsync());

        async Task<UndoOffer?> SendAsync()
        {
            DateChangeResult changed = await dates.ChangeDatesAsync(change.Form, CancellationToken.None);
            return changed.UndoToken is null ? null : UndoOffer.OfDates(change.TaskName, changed);
        }
    }
}
