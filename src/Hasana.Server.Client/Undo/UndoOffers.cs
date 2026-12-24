namespace Hasana.Server.Client.Undo;

internal sealed class UndoOffers : IUndoOffers
{
    public event EventHandler<UndoOffer>? Offered;

    public event EventHandler? Moved;

    public bool IsInDialog { get; private set; }

    public void Offer(UndoOffer offer) => Offered?.Invoke(this, offer);

    public void Move(bool isInDialog)
    {
        IsInDialog = isInDialog;
        Moved?.Invoke(this, EventArgs.Empty);
    }
}
