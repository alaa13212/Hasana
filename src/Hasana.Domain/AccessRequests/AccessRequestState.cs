namespace Hasana.Domain.AccessRequests;

/// <summary>Where an Access request stands.</summary>
public enum AccessRequestState
{
    /// <summary>Waiting for the owning team's lead or a Dispatcher to answer.</summary>
    Open,

    /// <summary>Answered by adding the requester as a Project member or Portfolio member.</summary>
    Granted,

    /// <summary>Answered by declining, with an optional reason.</summary>
    Declined,

    /// <summary>Closed by itself once the requester may read the item another way.</summary>
    NoLongerNeeded,
}
