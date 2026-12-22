namespace Hasana.Server.Client.Undo;

/// <summary>Carries each undoable task change to the message that offers to undo it.</summary>
public interface IUndoOffers
{
    event EventHandler<UndoOffer>? Offered;

    void Offer(UndoOffer offer);
}
