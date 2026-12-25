using Hasana.Domain.Turnstile;

namespace Hasana.Application.Turnstile;

/// <summary>The site key of the organisation's Turnstile keys, null without keys, and what Cloudflare last said of them.</summary>
public sealed record TurnstileSettings(string? SiteKey, TurnstileKeyState State)
{
    /// <summary>What is told of <paramref name="keys" />, null for none, without the secret.</summary>
    public static TurnstileSettings From(TurnstileKeys? keys) => new(keys?.SiteKey, keys?.State ?? TurnstileKeyState.Unchecked);
}
