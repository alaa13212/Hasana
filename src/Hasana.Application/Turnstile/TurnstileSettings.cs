using Hasana.Domain.Turnstile;

namespace Hasana.Application.Turnstile;

/// <summary>The site key of the organisation's Turnstile keys, null without keys, what Cloudflare last said of them, and whether Hasana can read the secret stored with it.</summary>
public sealed record TurnstileSettings(string? SiteKey, TurnstileKeyState State, bool IsSecretReadable = true)
{
    /// <summary>What is told of <paramref name="keys" />, null for none, without the secret.</summary>
    public static TurnstileSettings From(TurnstileKeys? keys, bool isSecretReadable) => new(keys?.SiteKey, keys?.State ?? TurnstileKeyState.Unchecked, isSecretReadable);

    /// <summary>The settings without keys.</summary>
    public TurnstileSettings WithoutKeys() => new(null, TurnstileKeyState.Unchecked);
}
