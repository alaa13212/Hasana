using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Undo;

internal sealed class UndoableDependencies(IDependencyService dependencies, IUndoOffers offers) : IUndoableDependencies
{
    public async Task SetAsync(string taskName, DependencyForm form)
    {
        form.IsNoticeHeld = true;
        DateChangeResult change = await dependencies.SetDependencyAsync(form, CancellationToken.None);
        if (change.Shifted.Count + change.Kept.Count > 0)
            offers.Offer(UndoOffer.OfDates(taskName, change) with { IsOfShiftsAlone = true });
    }
}
