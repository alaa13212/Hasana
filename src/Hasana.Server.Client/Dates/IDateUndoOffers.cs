namespace Hasana.Server.Client.Dates;

/// <summary>Carries each move of dates to the message that offers to undo it.</summary>
public interface IDateUndoOffers
{
    event EventHandler<DateUndoOffer>? Offered;

    void Offer(DateUndoOffer offer);
}
