namespace Hasana.Application.SignIn;

/// <summary>Re-checks sessions, each at its first use <see cref="SessionRecheck.INTERVAL" /> after its last re-check or <see cref="SessionSignIn.GROUPS_LIFETIME" /> after its groups were last read when that comes first, or up to <see cref="SessionRecheck.EARLY_WINDOW" /> sooner; on the server only, never called over HTTP.</summary>
public interface ISessionRechecks
{
    /// <summary>
    ///     Ends the session of a person not active, or whose password was reset or changed or authenticator code added or removed since, and one whose sign-in or email domain no longer stands; while the
    ///     provider's groups are the Team source, also one whose groups were last read <see cref="SessionSignIn.GROUPS_LIFETIME" /> ago or never, and one from
    ///     a password, except an admin's while the provider fails. Sets the person's roles first when the provider sends their groups again, and says when the person is deactivated.
    /// </summary>
    Task<SessionRecheck> RecheckAsync(SessionToRecheck session, CancellationToken cancellationToken);
}
