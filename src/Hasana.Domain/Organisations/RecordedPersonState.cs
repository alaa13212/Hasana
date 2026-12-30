namespace Hasana.Domain.Organisations;

/// <summary>What the change list says of a person before or after a workspace admin changed their access.</summary>
public enum RecordedPersonState
{
    Active,
    Deactivated,
    WorkspaceAdmin,
    NotWorkspaceAdmin,

    /// <summary>No copied password reset link works for the person.</summary>
    NoResetLink,

    /// <summary>A workspace admin made a password reset link for the person, to pass on themselves.</summary>
    ResetLinkCopied,

    /// <summary>Sign-in asked the person for an authenticator code.</summary>
    AuthenticatorCodeSet,

    /// <summary>The person's authenticator code was removed for them.</summary>
    AuthenticatorCodeRemoved,
}
