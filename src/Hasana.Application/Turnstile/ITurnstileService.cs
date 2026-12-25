using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Turnstile;

/// <summary>The organisation's keys to Cloudflare Turnstile; for workspace admins only.</summary>
[RemoteService]
public interface ITurnstileService
{
    Task<TurnstileSettings> GetSettingsAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Saves keys in place of those before, if any. Refuses with <see cref="Refusal.TurnstileKeysRefused" /> a secret Cloudflare rejects; while Cloudflare cannot be reached the keys are saved
    ///     unchecked.
    /// </summary>
    Task<TurnstileSettings> SaveKeysAsync(TurnstileKeysForm form, CancellationToken cancellationToken);

    /// <summary>Removes the keys.</summary>
    Task<TurnstileSettings> RemoveKeysAsync(CancellationToken cancellationToken);
}
