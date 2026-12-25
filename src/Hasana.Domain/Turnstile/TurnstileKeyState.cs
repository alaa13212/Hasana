namespace Hasana.Domain.Turnstile;

/// <summary>What Cloudflare last said of the organisation's Turnstile keys.</summary>
public enum TurnstileKeyState
{
    /// <summary>Nothing yet: it could not be reached when they were saved, and no sending asked it since.</summary>
    Unchecked,

    /// <summary>It knows them.</summary>
    Accepted,

    /// <summary>It refuses them.</summary>
    Refused,
}
