namespace Hasana.Application.SignIn;

/// <summary>The outcome of re-checking a session: it goes on, with the sign-in it now holds, or it ends.</summary>
public readonly record struct SessionRecheck
{
    /// <summary>The header of an answer that tells the browser its person's account is deactivated.</summary>
    public const string DEACTIVATED_HEADER = "X-Hasana-Deactivated";

    /// <summary>The longest a session in use goes between re-checks.</summary>
    public static readonly TimeSpan INTERVAL = TimeSpan.FromMinutes(30);

    /// <summary>The end of <see cref="INTERVAL" /> in which a request that opens a live-update connection re-checks its session early.</summary>
    public static readonly TimeSpan EARLY_WINDOW = TimeSpan.FromMinutes(5);

    /// <summary>The session ends.</summary>
    public static readonly SessionRecheck ENDED = default;

    /// <summary>The session, which would have gone on otherwise, ends with its person deactivated.</summary>
    public static readonly SessionRecheck DEACTIVATED = new() { IsDeactivated = true };

    /// <summary>Whether the session goes on.</summary>
    public bool IsLive { get; private init; }

    /// <summary>Whether the session ends with its person deactivated.</summary>
    public bool IsDeactivated { get; private init; }

    /// <summary>The sign-in the session holds from now on, while it goes on.</summary>
    public SessionSignIn SignIn { get; private init; }

    /// <summary>The session goes on holding <paramref name="signIn" />.</summary>
    public static SessionRecheck Continues(SessionSignIn signIn) => new() { IsLive = true, SignIn = signIn };
}
