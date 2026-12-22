namespace Hasana.Domain.Import;

/// <summary>Where a project row's sign-off stands.</summary>
public enum MappingSignOff
{
    /// <summary>Nobody has decided on the row since it was made or a change of its team or kind cleared the sign-off.</summary>
    Awaiting,

    SignedOff,

    /// <summary>The signer sent the row back with a note for a workspace admin.</summary>
    SentBack,
}
