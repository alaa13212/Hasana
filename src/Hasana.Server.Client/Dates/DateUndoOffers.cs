namespace Hasana.Server.Client.Dates;

internal sealed class DateUndoOffers : IDateUndoOffers
{
    public event EventHandler<DateUndoOffer>? Offered;

    public void Offer(DateUndoOffer offer) => Offered?.Invoke(this, offer);
}
