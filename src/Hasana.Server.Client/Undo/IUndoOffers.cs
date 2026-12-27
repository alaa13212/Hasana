namespace Hasana.Server.Client.Undo;

/// <summary>Carries each undoable change to the message that offers to undo it, and says where that message stands.</summary>
public interface IUndoOffers
{
    event EventHandler<UndoOffer>? Offered;

    /// <summary>Raised when the message moves into an open dialog or back to the page.</summary>
    event EventHandler? Moved;

    /// <summary>Whether the message stands in an open dialog, at its <see cref="Components.UndoOutlet" />, instead of on the page.</summary>
    bool IsInDialog { get; }

    /// <summary>Shows <paramref name="offer" /> to undo the change that is being sent.</summary>
    void Offer(UndoOffer offer);

    /// <summary>Moves the message into the dialog that opened, or back to the page.</summary>
    void Move(bool isInDialog);
}
