using System.Text;
using System.Text.Json;
using Hasana.Application.Agents;
using Hasana.Domain.Extensions;
using Hasana.Server.Apis.Agents;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;

namespace Hasana.Server.Apis.Extensions;

public static class AgentEndpointExtensions
{
    private const int MAX_BODY_BYTES = 16 * 1024;
    private const string FORM_CONTENT_TYPE = "application/x-www-form-urlencoded";
    private const string NO_STORE = "no-store";
    private const string CODE_GRANT = "authorization_code";
    private const string REFRESH_GRANT = "refresh_token";
    private const string NO_SECRET = "none";
    private const string CODE_RESPONSE = "code";

    /// <summary>The methods of a session's stream, which the endpoint keeps none of.</summary>
    private static readonly string[] STREAM_METHODS = [HttpMethods.Get, HttpMethods.Delete];

    /// <summary>
    ///     Maps what an agent's client talks to: the metadata it discovers Hasana by, registration, tokens, revocation and the MCP
    ///     endpoint, which takes an agent's access token and nothing else.
    /// </summary>
    public static IEndpointRouteBuilder MapAgents(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(AgentAddresses.RESOURCE_METADATA_PATH, ResourceMetadata).AllowAnonymous();
        endpoints.MapGet(AgentAddresses.RESOURCE_METADATA_PATH + AgentAddresses.MCP_PATH, ResourceMetadata).AllowAnonymous();
        endpoints.MapGet(AgentAddresses.SERVER_METADATA_PATH, ServerMetadata).AllowAnonymous();
        endpoints.Map("/.well-known/{**path}", () => Results.NotFound()).AllowAnonymous();
        endpoints.MapPost(AgentAddresses.REGISTRATION_PATH, (Delegate)RegisterAsync).AllowAnonymous();
        endpoints.MapPost(AgentAddresses.TOKEN_PATH, (Delegate)TokenAsync).AllowAnonymous();
        endpoints.MapPost(AgentAddresses.REVOCATION_PATH, (Delegate)RevokeAsync).AllowAnonymous();
        endpoints.MapMcp(AgentAddresses.MCP_PATH).RequireAuthorization(AgentPolicy.NAME);
        endpoints.MapMethods(AgentAddresses.MCP_PATH, STREAM_METHODS, () => Results.StatusCode(StatusCodes.Status405MethodNotAllowed)).AllowAnonymous();
        return endpoints;
    }

    private static IResult ResourceMetadata(HttpContext http)
    {
        string root = http.RequestServices.GetRequiredService<IHasanaAddress>().Root;
        return Results.Json(new Dictionary<string, object>
        {
            ["resource"] = root + AgentAddresses.MCP_PATH,
            ["authorization_servers"] = new[] { root },
            ["scopes_supported"] = AgentScopes.All,
            ["bearer_methods_supported"] = new[] { "header" },
            ["resource_name"] = "Hasana",
        });
    }

    private static IResult ServerMetadata(HttpContext http)
    {
        string root = http.RequestServices.GetRequiredService<IHasanaAddress>().Root;
        return Results.Json(new Dictionary<string, object>
        {
            ["issuer"] = root,
            ["authorization_endpoint"] = root + AgentAddresses.AUTHORIZE_PATH,
            ["token_endpoint"] = root + AgentAddresses.TOKEN_PATH,
            ["revocation_endpoint"] = root + AgentAddresses.REVOCATION_PATH,
            ["revocation_endpoint_auth_methods_supported"] = new[] { NO_SECRET },
            ["registration_endpoint"] = root + AgentAddresses.REGISTRATION_PATH,
            ["response_types_supported"] = new[] { CODE_RESPONSE },
            ["response_modes_supported"] = new[] { "query" },
            ["grant_types_supported"] = new[] { CODE_GRANT, REFRESH_GRANT },
            ["code_challenge_methods_supported"] = new[] { "S256" },
            ["token_endpoint_auth_methods_supported"] = new[] { NO_SECRET },
            ["scopes_supported"] = AgentScopes.All,
            ["client_id_metadata_document_supported"] = true,
            ["authorization_response_iss_parameter_supported"] = true,
        });
    }

    private static async Task<IResult> RegisterAsync(HttpContext http)
    {
        try
        {
            ClientRegistration registration = await ReadRegistrationAsync(http);
            RegisteredAgentClient client = await http.RequestServices.GetRequiredService<IAgentTokenService>().RegisterAsync(registration, http.RequestAborted);
            return Results.Json(new Dictionary<string, object>
            {
                ["client_id"] = client.ClientId,
                ["client_id_issued_at"] = client.RegisteredAt.ToUnixTimeSeconds(),
                ["client_name"] = client.Name,
                ["redirect_uris"] = client.ReturnAddresses,
                ["grant_types"] = new[] { CODE_GRANT, REFRESH_GRANT },
                ["response_types"] = new[] { CODE_RESPONSE },
                ["token_endpoint_auth_method"] = NO_SECRET,
            }, statusCode: StatusCodes.Status201Created);
        }
        catch (OAuthException refused)
        {
            return Fault(refused);
        }
    }

    private static async Task<IResult> TokenAsync(HttpContext http)
    {
        http.Response.Headers.CacheControl = NO_STORE;
        IAgentTokenService tokens = http.RequestServices.GetRequiredService<IAgentTokenService>();
        try
        {
            Dictionary<string, StringValues> form = await ReadFormAsync(http);
            IssuedTokens issued = Field(form, "grant_type") switch
            {
                CODE_GRANT => await tokens.ExchangeAsync(new CodeExchange(Field(form, "code"), Field(form, "client_id"), Field(form, "redirect_uri"),
                    Field(form, "code_verifier"), Field(form, "resource")), http.RequestAborted),
                REFRESH_GRANT => await tokens.RefreshAsync(new TokenRefresh(Field(form, "refresh_token"), Field(form, "client_id"), Field(form, "resource")),
                    http.RequestAborted),
                _ => throw new OAuthException(OAuthException.UNSUPPORTED_GRANT_TYPE, "Use authorization_code or refresh_token."),
            };
            return Results.Json(new Dictionary<string, object>
            {
                ["access_token"] = issued.AccessToken,
                ["token_type"] = "Bearer",
                ["expires_in"] = (int)issued.AccessLifetime.TotalSeconds,
                ["refresh_token"] = issued.RefreshToken,
                ["scope"] = issued.Scope,
            });
        }
        catch (OAuthException refused)
        {
            return Fault(refused);
        }
    }

    private static async Task<IResult> RevokeAsync(HttpContext http)
    {
        try
        {
            Dictionary<string, StringValues> form = await ReadFormAsync(http);
            await http.RequestServices.GetRequiredService<IAgentTokenService>().RevokeAsync(new TokenRevocation(Field(form, "token"), Field(form, "client_id")), http.RequestAborted);
            return Results.Ok();
        }
        catch (OAuthException refused)
        {
            return Fault(refused);
        }
    }

    private static IResult Fault(OAuthException refused) => Results.Json(
        new Dictionary<string, string> { ["error"] = refused.Error, ["error_description"] = refused.Message }, statusCode: StatusCodes.Status400BadRequest);

    private static async Task<byte[]> ReadBodyAsync(HttpContext http) =>
        await http.Request.Body.ReadWithinAsync(MAX_BODY_BYTES, http.RequestAborted)
        ?? throw new OAuthException(OAuthException.INVALID_REQUEST, "The request is too large.");

    private static async Task<ClientRegistration> ReadRegistrationAsync(HttpContext http)
    {
        byte[] body = await ReadBodyAsync(http);
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            JsonElement metadata = document.RootElement;
            string? name = metadata.TryGetProperty("client_name", out JsonElement named) ? named.GetString() : null;
            string[] returnAddresses = metadata.GetProperty("redirect_uris").EnumerateArray().Select(address => address.GetString() ?? string.Empty).ToArray();
            return new ClientRegistration(name, returnAddresses);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            throw new OAuthException(OAuthException.INVALID_CLIENT_METADATA, "Send a JSON object with redirect_uris.");
        }
    }

    private static async Task<Dictionary<string, StringValues>> ReadFormAsync(HttpContext http)
    {
        if (http.Request.ContentType?.StartsWith(FORM_CONTENT_TYPE, StringComparison.OrdinalIgnoreCase) != true)
            throw new OAuthException(OAuthException.INVALID_REQUEST, $"Send {FORM_CONTENT_TYPE}.");

        Dictionary<string, StringValues> form = QueryHelpers.ParseQuery(Encoding.UTF8.GetString(await ReadBodyAsync(http)));
        return form.Values.Any(values => values.Count > 1)
            ? throw new OAuthException(OAuthException.INVALID_REQUEST, "Send each parameter once.")
            : form;
    }

    private static string? Field(Dictionary<string, StringValues> form, string name) => form.TryGetValue(name, out StringValues value) ? value.ToString() : null;
}
