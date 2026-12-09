namespace Hasana.Application.SignIn;

/// <summary>The session of the browser making the current request; on the server only, never called over HTTP.</summary>
public interface ICurrentSession
{
    /// <summary>The id of the person the session belongs to, or null when the browser has no live session.</summary>
    long? PersonId { get; }

    /// <summary>Starts a session for <paramref name="person" /> in this browser.</summary>
    Task StartAsync(SignedInPerson person);

    /// <summary>Ends this browser's session.</summary>
    Task EndAsync();
}
