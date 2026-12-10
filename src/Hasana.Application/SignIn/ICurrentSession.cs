namespace Hasana.Application.SignIn;

/// <summary>The session of the browser making the current request; on the server only, never called over HTTP.</summary>
public interface ICurrentSession
{
    /// <summary>The id of the person the session belongs to, or null when the browser has no live session.</summary>
    long? PersonId { get; }

    /// <summary>
    ///     Starts a session for <paramref name="person" /> in this browser; <paramref name="providerRefreshToken" /> is what
    ///     the sign-in provider gave a provider sign-in to keep the session's re-checks going, null otherwise.
    /// </summary>
    Task StartAsync(SignedInPerson person, string? providerRefreshToken = null);

    /// <summary>Ends this browser's session.</summary>
    Task EndAsync();
}
