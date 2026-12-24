namespace Hasana.Application.SignIn;

/// <summary>The session of the browser, or the connection of the agent, making the current request; on the server only, never called over HTTP.</summary>
public interface ICurrentSession
{
    /// <summary>The id of the person the session belongs to, or null when the browser has no live session and outside a request.</summary>
    long? PersonId { get; }

    /// <summary>Whether the request is an agent's, acting for the person.</summary>
    bool IsAgent { get; }

    /// <summary>The sign-in the browser's session came from; a session with no record of it counts as a password session.</summary>
    Task<SessionSignIn> GetSignInAsync();

    /// <summary>Starts a session for <paramref name="person" />, who signed in with <paramref name="signIn" />, in this browser.</summary>
    Task StartAsync(SignedInPerson person, SessionSignIn signIn);

    /// <summary>Ends this browser's session.</summary>
    Task EndAsync();
}
