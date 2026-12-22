namespace Hasana.Server.Client.Undo;

internal sealed class UndoOffers : IUndoOffers
{
    public event EventHandler<UndoOffer>? Offered;

    public void Offer(UndoOffer offer) => Offered?.Invoke(this, offer);
}
