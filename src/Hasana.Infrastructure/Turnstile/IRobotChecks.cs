using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Turnstile;

/// <summary>Has Turnstile check people without an account while the organisation has keys to it.</summary>
internal interface IRobotChecks
{
    /// <summary>The key browsers show the check with; null while the organisation has no keys and nobody is checked.</summary>
    Task<string?> FindSiteKeyAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Refuses with <see cref="Refusal.RobotCheckNotPassed" /> a visitor whose <paramref name="token" /> Cloudflare gives no pass, and with <see cref="Refusal.RobotCheckUnreachable" />
    ///     every visitor while it cannot be asked. Tells the workspace admins once when it comes to refuse the secret.
    /// </summary>
    Task RequirePassedAsync(string? token, CancellationToken cancellationToken);
}
