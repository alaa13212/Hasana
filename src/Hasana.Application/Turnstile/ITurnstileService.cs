using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Turnstile;

/// <summary>The organisation's keys to Cloudflare Turnstile; for workspace admins only.</summary>
[RemoteService]
public interface ITurnstileService
{
    Task<TurnstileSettings> GetSettingsAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Saves keys in place of those before, if any. Refuses with <see cref="Refusal.TurnstileKeysRefused" /> a secret Cloudflare rejects. The keys are saved unchecked while
    ///     Cloudflare cannot be reached, or when the site key was not checked in the browser.
    /// </summary>
    Task<TurnstileSettings> SaveKeysAsync(TurnstileKeysForm form, CancellationToken cancellationToken);

    /// <summary>Removes the keys.</summary>
    Task<TurnstileSettings> RemoveKeysAsync(CancellationToken cancellationToken);
}
