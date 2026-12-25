using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Turnstile;

internal sealed class TurnstileClient(IHttpClientFactory clients, ILogger<TurnstileClient> logger) : ITurnstileClient
{
    public const string HTTP_CLIENT_NAME = "Turnstile";

    private const string ADDRESS = "https://challenges.cloudflare.com/turnstile/v0/siteverify";
    private const string INVALID_SECRET = "invalid-input-secret";

    /// <summary>What Cloudflare says of a visitor's token that is wrong, too old or used before.</summary>
    private static readonly string[] INVALID_TOKEN = ["missing-input-response", "invalid-input-response", "timeout-or-duplicate"];

    /// <summary>How long Cloudflare may take to answer.</summary>
    public static readonly TimeSpan ANSWER_TIMEOUT = TimeSpan.FromSeconds(10);

    public async Task<TurnstileAnswer> AskAsync(string secret, string token, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await clients.CreateClient(HTTP_CLIENT_NAME).PostAsJsonAsync(ADDRESS, new Question(secret, token), cancellationToken);
            Verdict? verdict = await response.Content.ReadFromJsonAsync<Verdict>(cancellationToken);
            if (verdict?.IsPassed == true)
                return TurnstileAnswer.Passed;

            string[] errors = verdict?.Errors ?? [];
            if (errors.Contains(INVALID_SECRET))
                return TurnstileAnswer.KeysRefused;

            if (errors.Intersect(INVALID_TOKEN).Any())
                return TurnstileAnswer.NotPassed;

            logger.LogWarning("Turnstile: Cloudflare gave no verdict. Status={Status} Errors={Errors}", (int)response.StatusCode, string.Join(',', errors));
        }
        catch (Exception failure) when (failure is HttpRequestException or JsonException || (failure is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning(failure, "Turnstile: Cloudflare could not be reached. Check that the server can connect to challenges.cloudflare.com on port 443.");
        }

        return TurnstileAnswer.Unreachable;
    }

    /// <summary>What Cloudflare is asked.</summary>
    private sealed record Question([property: JsonPropertyName("secret")] string Secret, [property: JsonPropertyName("response")] string Token);

    /// <summary>What Cloudflare answers.</summary>
    private sealed record Verdict([property: JsonPropertyName("success")] bool IsPassed, [property: JsonPropertyName("error-codes")] string[]? Errors);
}
