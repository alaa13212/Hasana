namespace Hasana.Domain.AccessRequests;

/// <summary>Where an Access request stands.</summary>
public enum AccessRequestState
{
    /// <summary>Waiting for an answer: of the owning team's lead or a Dispatcher, or of a workspace admin for an Organisation goal.</summary>
    Open,

    /// <summary>Answered by adding the requester as a Project member, Portfolio member or Goal member.</summary>
    Granted,

    /// <summary>Answered by declining, with an optional reason.</summary>
    Declined,

    /// <summary>Closed by itself once the requester may read the item another way, the item is gone or the requester is deactivated.</summary>
    NoLongerNeeded,
}
