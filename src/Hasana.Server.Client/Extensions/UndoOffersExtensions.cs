using Hasana.Application.Tasks;
using Hasana.Server.Client.Undo;

namespace Hasana.Server.Client.Extensions;

/// <summary>What screens offer to undo in the same way.</summary>
public static class UndoOffersExtensions
{
    /// <summary>Shows the shifts a dependency of the task named <paramref name="taskName" /> made, with an offer to undo them, and the tasks it left in conflict; nothing when it reached none.</summary>
    public static void OfferShifts(this IUndoOffers offers, string taskName, DateChangeResult change)
    {
        if (change.Shifted.Count + change.Kept.Count > 0)
            offers.Offer(UndoOffer.OfDates(taskName, change));
    }
}
