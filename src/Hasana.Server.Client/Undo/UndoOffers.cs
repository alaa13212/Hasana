using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Undo;

internal sealed class UndoOffers : IUndoOffers
{
    public event EventHandler<UndoOffer>? Offered;

    public event EventHandler? Moved;

    public bool IsInDialog { get; private set; }

    public void Offer(UndoOffer offer)
    {
        SentChange? change = offer.IsOfShiftsAlone || !offer.CanUndo ? null : SentChange.Current;
        if (change is not null)
            change.IsOffered = true;

        Offered?.Invoke(this, offer with { Change = change });
    }

    public void Move(bool isInDialog)
    {
        IsInDialog = isInDialog;
        Moved?.Invoke(this, EventArgs.Empty);
    }
}
