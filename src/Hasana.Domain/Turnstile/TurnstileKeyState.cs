namespace Hasana.Domain.Turnstile;

/// <summary>What Cloudflare last said of the organisation's Turnstile keys.</summary>
public enum TurnstileKeyState
{
    /// <summary>Nothing yet of both: it could not be reached, or did not say, when they were saved, and no visitor passed its check since.</summary>
    Unchecked,

    /// <summary>It accepted both when they were saved, or a visitor passed its check since.</summary>
    Accepted,

    /// <summary>It refuses the secret.</summary>
    Refused,
}
