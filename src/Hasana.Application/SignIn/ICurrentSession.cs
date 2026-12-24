namespace Hasana.Application.SignIn;

/// <summary>The session of the browser, or the connection of the agent, making the current request; on the server only, never called over HTTP.</summary>
public interface ICurrentSession
{
    /// <summary>The id of the person the session belongs to, or null when the browser has no live session and outside a request.</summary>
    long? PersonId { get; }

    /// <summary>Whether the request is an agent's, acting for the person.</summary>
    bool IsAgent { get; }

    /// <summary>The sign-in provider's refresh token the browser's session holds, or null when it holds none.</summary>
    Task<string?> GetProviderRefreshTokenAsync();

    /// <summary>
    ///     Starts a session for <paramref name="person" /> in this browser; <paramref name="providerRefreshToken" /> is what
    ///     the sign-in provider gave a provider sign-in to keep the session's re-checks going, null otherwise.
    /// </summary>
    Task StartAsync(SignedInPerson person, string? providerRefreshToken = null);

    /// <summary>Ends this browser's session.</summary>
    Task EndAsync();
}
