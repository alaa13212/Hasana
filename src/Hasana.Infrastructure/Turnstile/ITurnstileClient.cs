namespace Hasana.Infrastructure.Turnstile;

/// <summary>Asks Cloudflare Turnstile about its checks of visitors.</summary>
internal interface ITurnstileClient
{
    /// <summary>What Cloudflare says of <paramref name="token" />, which its check gave a visitor's browser, to whoever holds <paramref name="secret" />.</summary>
    Task<TurnstileAnswer> AskAsync(string secret, string token, CancellationToken cancellationToken);
}
