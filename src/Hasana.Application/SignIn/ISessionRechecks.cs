namespace Hasana.Application.SignIn;

/// <summary>Re-checks sessions, each at its first use <see cref="SessionRecheck.INTERVAL" /> after its last re-check or up to <see cref="SessionRecheck.EARLY_WINDOW" /> sooner; on the server only, never called over HTTP.</summary>
public interface ISessionRechecks
{
    /// <summary>
    ///     Checks that the session's person still exists and is active, that password sign-in is not off when the session
    ///     came from a password and, when the session holds a provider refresh token, that the provider still honours it.
    /// </summary>
    Task<SessionRecheck> RecheckAsync(SessionToRecheck session, CancellationToken cancellationToken);
}
