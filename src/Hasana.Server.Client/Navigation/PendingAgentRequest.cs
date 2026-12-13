using System.Globalization;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Navigation;

internal sealed class PendingAgentRequest(IBrowserStorage storage, TimeProvider clock) : IPendingAgentRequest
{
    private const string KEY = "hasana.pending-agent";
    private const char SEPARATOR = '|';

    /// <summary>How long a kept request is still taken up, long enough to sign in.</summary>
    private static readonly TimeSpan LIFETIME = TimeSpan.FromMinutes(10);

    public Task KeepAsync(string query) => storage.SetAsync(KEY, string.Create(CultureInfo.InvariantCulture, $"{clock.GetUtcNow().ToUnixTimeSeconds()}{SEPARATOR}{query}"));

    public async Task<string?> TakeAsync()
    {
        if (await storage.GetAsync(KEY) is not { Length: > 0 } kept)
            return null;

        await storage.SetAsync(KEY, string.Empty);
        return kept.Split(SEPARATOR, 2) is [{ } at, { } query]
               && long.TryParse(at, CultureInfo.InvariantCulture, out long seconds)
               && clock.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds(seconds) < LIFETIME
            ? query
            : null;
    }
}
