namespace Hasana.Application.SignIn;

/// <summary>The outcome of re-checking a session: it goes on, with the refresh token it now holds, or it ends.</summary>
public readonly record struct SessionRecheck
{
    /// <summary>The longest a session in use goes between re-checks.</summary>
    public static readonly TimeSpan INTERVAL = TimeSpan.FromMinutes(30);

    /// <summary>The end of <see cref="INTERVAL" /> in which a request that opens a live-update connection re-checks its session early.</summary>
    public static readonly TimeSpan EARLY_WINDOW = TimeSpan.FromMinutes(5);

    /// <summary>The session ends.</summary>
    public static readonly SessionRecheck ENDED = default;

    /// <summary>Whether the session goes on.</summary>
    public bool IsLive { get; private init; }

    /// <summary>The provider refresh token the session holds from now on, or null when it holds none.</summary>
    public string? ProviderRefreshToken { get; private init; }

    /// <summary>The session goes on holding <paramref name="providerRefreshToken" />.</summary>
    public static SessionRecheck Continues(string? providerRefreshToken) => new() { IsLive = true, ProviderRefreshToken = providerRefreshToken };
}
