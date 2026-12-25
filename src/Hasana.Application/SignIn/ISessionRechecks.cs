namespace Hasana.Application.SignIn;

/// <summary>Re-checks sessions, each at its first use <see cref="SessionRecheck.INTERVAL" /> after its last re-check or <see cref="SessionSignIn.GROUPS_LIFETIME" /> after its groups were last read when that comes first, or up to <see cref="SessionRecheck.EARLY_WINDOW" /> sooner; on the server only, never called over HTTP.</summary>
public interface ISessionRechecks
{
    /// <summary>
    ///     Ends the session of a person who is not active, one from before their password was last reset, one whose sign-in no longer stands, one
    ///     from the provider whose person's email domain is no longer allowed and, while the provider's groups are the Team source, one from it whose
    ///     groups were last read <see cref="SessionSignIn.GROUPS_LIFETIME" /> ago or never. Sets the person's roles first when the provider sends their groups again.
    /// </summary>
    Task<SessionRecheck> RecheckAsync(SessionToRecheck session, CancellationToken cancellationToken);
}
