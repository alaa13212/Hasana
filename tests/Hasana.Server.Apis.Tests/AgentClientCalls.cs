using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hasana.Application.Agents;
using Hasana.Domain.Agents;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>What an agent's client does against a server, over the same HTTP a real one uses.</summary>
internal sealed class AgentClientCalls(HasanaSession server)
{
    public const string RETURN_ADDRESS = "http://127.0.0.1:5000/callback";

    /// <summary>The address the tests' clients reach Hasana at.</summary>
    public const string ROOT = "http://localhost";

    public const string MCP_ADDRESS = ROOT + "/mcp";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async Task<string> RegisterAsync(string name = "Desk helper", params string[] returnAddresses)
    {
        Answer answer = await PostRegistrationAsync(new { client_name = name, redirect_uris = returnAddresses.Length == 0 ? [RETURN_ADDRESS] : returnAddresses });
        Assert.Equal(HttpStatusCode.Created, answer.Status);
        return answer.Text("client_id");
    }

    public async Task<Answer> PostRegistrationAsync(object metadata) =>
        await ReadAsync(await server.CreateClient().PostAsJsonAsync("/oauth/register", metadata, Ct));

    public async Task<Answer> PostTokenAsync(Dictionary<string, string> form)
    {
        using FormUrlEncodedContent content = new(form);
        return await ReadAsync(await server.CreateClient().PostAsync("/oauth/token", content, Ct));
    }

    /// <summary>A request for the consent page, with the verifier that answers its PKCE challenge.</summary>
    public static Attempt NewAttempt(string clientId, string returnAddress = RETURN_ADDRESS)
    {
        string verifier = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        AuthorizationQuery query = new()
        {
            ClientId = clientId,
            RedirectUri = returnAddress,
            ResponseType = "code",
            CodeChallenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))),
            CodeChallengeMethod = "S256",
            State = "a state of the client's",
            Resource = MCP_ADDRESS,
        };
        return new Attempt(query, verifier);
    }

    public IAgentConsentService Consent(CookieContainer browser) => server.Api<IAgentConsentService>(browser);

    /// <summary>The person in <paramref name="browser" /> allows <paramref name="attempt" />; the code the client gets.</summary>
    public async Task<string> ApproveAsync(CookieContainer browser, Attempt attempt)
    {
        ApproveAgentForm form = await FormAsync(browser, attempt);
        return ParameterOf(await Consent(browser).ApproveAsync(form, Ct), "code");
    }

    /// <summary>The approval that the consent page of <paramref name="attempt" /> sends for the person in <paramref name="browser" />.</summary>
    public async Task<ApproveAgentForm> FormAsync(CookieContainer browser, Attempt attempt)
    {
        ConsentView view = await Consent(browser).DescribeAsync(attempt.Query, Ct);
        return new ApproveAgentForm { Request = attempt.Query, PersonId = view.PersonId, Access = attempt.Access, HasanaAddress = HasanaServer.BROWSER_ADDRESS };
    }

    public static string ParameterOf(string address, string name) =>
        QueryHelpers.ParseQuery(new Uri(address).Query).TryGetValue(name, out StringValues value) ? value.ToString() : string.Empty;

    public static Dictionary<string, string> CodeForm(Attempt attempt, string code) => new()
    {
        ["grant_type"] = "authorization_code",
        ["code"] = code,
        ["client_id"] = attempt.Query.ClientId!,
        ["redirect_uri"] = attempt.Query.RedirectUri!,
        ["code_verifier"] = attempt.Verifier,
        ["resource"] = MCP_ADDRESS,
    };

    public static Dictionary<string, string> RefreshForm(Connected connected) => new()
    {
        ["grant_type"] = "refresh_token",
        ["refresh_token"] = connected.RefreshToken,
        ["client_id"] = connected.ClientId,
    };

    /// <summary>Registers a client and connects it as the agent of the person in <paramref name="browser" />.</summary>
    public async Task<Connected> ConnectAsync(CookieContainer browser, AgentAccess access = AgentAccess.ReadAndChange) =>
        await ConnectClientAsync(browser, NewAttempt(await RegisterAsync()) with { Access = access });

    /// <summary>Connects the client of <paramref name="attempt" /> as the agent of the person in <paramref name="browser" />.</summary>
    public async Task<Connected> ConnectClientAsync(CookieContainer browser, Attempt attempt)
    {
        Answer answer = await PostTokenAsync(CodeForm(attempt, await ApproveAsync(browser, attempt)));
        Assert.Equal(HttpStatusCode.OK, answer.Status);
        return new Connected(attempt.Query.ClientId!, answer.Text("access_token"), answer.Text("refresh_token"));
    }

    /// <summary>The status of a tool list asked of the MCP endpoint with <paramref name="accessToken" />.</summary>
    public async Task<HttpStatusCode> CallMcpAsync(string? accessToken) => (await SendMcpAsync(accessToken)).StatusCode;

    public async Task<HttpResponseMessage> SendMcpAsync(string? accessToken, Action<HttpRequestMessage>? change = null)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, "/mcp");
        request.Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "tools/list" });
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (accessToken is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        change?.Invoke(request);
        return await server.CreateClient().SendAsync(request, Ct);
    }

    /// <summary>The official MCP client, connected to the server with <paramref name="accessToken" />.</summary>
    public async Task<McpClient> OpenMcpAsync(string accessToken)
    {
        HttpClientTransportOptions options = new()
        {
            Endpoint = new Uri(MCP_ADDRESS),
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {accessToken}" },
        };
        return await McpClient.CreateAsync(new HttpClientTransport(options, server.CreateClient(), ownsHttpClient: true), cancellationToken: Ct);
    }

    private static async Task<Answer> ReadAsync(HttpResponseMessage response)
    {
        string body = await response.Content.ReadAsStringAsync(Ct);
        return new Answer(response.StatusCode, body.StartsWith('{') ? JsonSerializer.Deserialize<JsonElement>(body) : default);
    }

    internal sealed record Answer(HttpStatusCode Status, JsonElement Body)
    {
        public string Text(string name) => Body.GetProperty(name).GetString()!;
    }

    internal sealed record Attempt(AuthorizationQuery Query, string Verifier, AgentAccess Access = AgentAccess.ReadAndChange);

    internal sealed record Connected(string ClientId, string AccessToken, string RefreshToken);
}
