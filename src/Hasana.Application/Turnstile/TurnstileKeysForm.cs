using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Turnstile;

namespace Hasana.Application.Turnstile;

/// <summary>The keys of a Turnstile widget, as a workspace admin copies them from Cloudflare.</summary>
public sealed class TurnstileKeysForm
{
    public const int MAX_SECRET_LENGTH = 200;

    [RequiredText(Refusal.MissingTurnstileSiteKey, TurnstileKeys.MAX_SITE_KEY_LENGTH)]
    public string SiteKey { get; set; } = string.Empty;

    /// <summary>The secret key; stored encrypted and never shown again.</summary>
    [RequiredText(Refusal.MissingTurnstileSecret, MAX_SECRET_LENGTH)]
    public string Secret { get; set; } = string.Empty;

    /// <summary>Whether Cloudflare accepted the site key in the browser of the workspace admin.</summary>
    public bool IsSiteKeyChecked { get; set; }
}
