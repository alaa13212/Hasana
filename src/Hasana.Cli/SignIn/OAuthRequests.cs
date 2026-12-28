using System.Text.Json;
using Hasana.Application.Agents;

namespace Hasana.Cli.SignIn;

/// <summary>What the CLI asks Hasana's authorization server.</summary>
internal sealed class OAuthRequests(CliHost host)
{
    private const string CLIENT_NAME = "Hasana CLI";

    private static readonly JsonSerializerOptions OAUTH_JSON = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>The address the Hasana reached at <paramref name="address" /> calls its own.</summary>
    public async Task<string> OwnAddressAsync(string address, CancellationToken cancellationToken)
    {
        try
        {
            using HttpClient http = new(host.NewHandler());
            JsonElement server = await http.GetFromJsonAsync<JsonElement>(address + AgentAddresses.SERVER_METADATA_PATH, cancellationToken);
            return server.GetProperty("issuer").GetString()!;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new CliException($"No Hasana answers at {address}: {exception.Message}");
        }
    }

    public async Task<OAuthClient> RegisterAsync(string address, string returnAddress, CancellationToken cancellationToken)
    {
        using JsonContent content = JsonContent.Create(new { client_name = CLIENT_NAME, redirect_uris = new[] { returnAddress } });
        JsonElement client = await PostAsync<JsonElement>(address + AgentAddresses.REGISTRATION_PATH, content, cancellationToken);
        return new OAuthClient(address, client.GetProperty("client_id").GetString()!);
    }

    /// <summary>Trades <paramref name="code" /> for a new connection.</summary>
    public Task<SavedSignIn> ExchangeAsync(OAuthClient client, ReturnedCode code, CancellationToken cancellationToken) => PostTokenAsync(client, new Dictionary<string, string>
    {
        ["grant_type"] = "authorization_code",
        ["code"] = code.Code,
        ["redirect_uri"] = code.ReturnAddress,
        ["code_verifier"] = code.Verifier,
        ["client_id"] = client.ClientId,
        ["resource"] = client.Address + AgentAddresses.MCP_PATH,
    }, cancellationToken);

    /// <summary>Trades the refresh token of <paramref name="signIn" /> for fresh tokens.</summary>
    public Task<SavedSignIn> RefreshAsync(SavedSignIn signIn, CancellationToken cancellationToken) => PostTokenAsync(new OAuthClient(signIn.Address, signIn.ClientId), new Dictionary<string, string>
    {
        ["grant_type"] = "refresh_token",
        ["refresh_token"] = signIn.RefreshToken,
        ["client_id"] = signIn.ClientId,
    }, cancellationToken);

    /// <summary>Ends the connection of <paramref name="signIn" />.</summary>
    public async Task RevokeAsync(SavedSignIn signIn, CancellationToken cancellationToken)
    {
        using HttpClient http = new(host.NewHandler());
        using FormUrlEncodedContent form = new(new Dictionary<string, string> { ["token"] = signIn.RefreshToken, ["client_id"] = signIn.ClientId });
        using HttpResponseMessage response = await http.PostAsync(signIn.Address + AgentAddresses.REVOCATION_PATH, form, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    private async Task<SavedSignIn> PostTokenAsync(OAuthClient client, Dictionary<string, string> fields, CancellationToken cancellationToken)
    {
        using FormUrlEncodedContent form = new(fields);
        TokenAnswer answer = await PostAsync<TokenAnswer>(client.Address + AgentAddresses.TOKEN_PATH, form, cancellationToken);
        return new SavedSignIn(client.Address, client.ClientId, answer.AccessToken, host.Clock.GetUtcNow().AddSeconds(answer.ExpiresIn), answer.RefreshToken, answer.Scope);
    }

    /// <summary>What <paramref name="address" /> answers to <paramref name="content" />; throws an <see cref="OAuthException" /> when it refuses.</summary>
    private async Task<T> PostAsync<T>(string address, HttpContent content, CancellationToken cancellationToken)
    {
        using HttpClient http = new(host.NewHandler());
        using HttpResponseMessage response = await http.PostAsync(address, content, cancellationToken);
        string body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!body.StartsWith('{'))
            throw new HttpRequestException($"{address} answered {(int)response.StatusCode} without JSON.");

        if (response.IsSuccessStatusCode)
            return JsonSerializer.Deserialize<T>(body, OAUTH_JSON)!;

        Dictionary<string, JsonElement> refused = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(body)!;
        throw new OAuthException(refused.GetValueOrDefault("error").ToString(), refused.GetValueOrDefault("error_description").ToString());
    }
}
