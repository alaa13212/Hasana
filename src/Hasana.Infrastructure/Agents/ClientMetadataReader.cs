using System.Diagnostics.CodeAnalysis;
using Hasana.Domain.Extensions;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hasana.Application.Refusals;
using Hasana.Domain.Agents;
using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Agents;

/// <summary>
///     Reads a client metadata document over https from a public host, following no redirect and taking no more than
///     <see cref="MAX_DOCUMENT_BYTES" /> or <see cref="TIMEOUT" />.
/// </summary>
internal sealed class ClientMetadataReader(IHttpClientFactory httpClients, IHostResolver resolver, ILogger<ClientMetadataReader> logger) : IClientMetadataReader
{
    /// <summary>The name of the <see cref="HttpClient" /> that reaches clients' hosts.</summary>
    public const string HTTP_CLIENT_NAME = "ClientMetadata";

    private const int MAX_DOCUMENT_BYTES = 16 * 1024;
    private const string NO_AUTHENTICATION = "none";

    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(5);

    /// <summary>The handler that connects only to public addresses, checked at the moment of connecting.</summary>
    public static SocketsHttpHandler CreateHandler(IHostResolver resolver) => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false,
        ConnectCallback = async (context, cancellationToken) =>
        {
            IPAddress[] addresses = await ReadPublicAsync(resolver, context.DnsEndPoint.Host, cancellationToken);
            Socket socket = new(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        },
    };

    public async Task<ClientMetadata> ReadAsync(string address, CancellationToken cancellationToken)
    {
        if (!IsDocumentAddress(address, out Uri? document))
            throw new RefusedException(Refusal.UnreadableClientMetadata);

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TIMEOUT);
        try
        {
            await ReadPublicAsync(resolver, document.DnsSafeHost, timeout.Token);
            byte[] body = await DownloadAsync(document, timeout.Token);
            return Parse(address, body);
        }
        catch (Exception exception) when (exception is HttpRequestException or SocketException or JsonException or IOException
                                          || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning("Agent client metadata document unreadable at Address={Address} Reason={Reason}", address, exception.Message);
            throw new RefusedException(Refusal.UnreadableClientMetadata);
        }
    }

    /// <summary>The addresses of <paramref name="host" />, all of them public; throws when any is not.</summary>
    private static async Task<IPAddress[]> ReadPublicAsync(IHostResolver resolver, string host, CancellationToken cancellationToken)
    {
        IReadOnlyList<IPAddress> addresses = await resolver.ResolveAsync(host, cancellationToken);
        if (addresses.Count == 0 || !addresses.All(address => address.IsPublic()))
            throw new HttpRequestException($"The host {host} has no public address only.");

        return addresses.ToArray();
    }

    /// <summary>Whether <paramref name="address" /> is an https address with a path, written as it is read, and no fragment or user info.</summary>
    private static bool IsDocumentAddress(string address, [NotNullWhen(true)] out Uri? document) =>
        Uri.TryCreate(address, UriKind.Absolute, out document)
        && document.Scheme == Uri.UriSchemeHttps
        && document.AbsoluteUri == address
        && document.AbsolutePath.Length > 1
        && document.UserInfo.Length == 0
        && !address.Contains('#')
        && address.Length <= AgentClient.MAX_CLIENT_ID_LENGTH;

    private static ClientMetadata Parse(string address, byte[] body)
    {
        ClientDocument? document = JsonSerializer.Deserialize<ClientDocument>(body);
        string name = document?.ClientName?.AsClientName() ?? string.Empty;
        string[] returnAddresses = (document?.RedirectUris ?? [])
            .OfType<string>()
            .Where(RedirectAddress.IsAllowed)
            .Take(AgentClient.MAX_RETURN_ADDRESSES)
            .ToArray();
        if (document?.ClientId != address || name.Length == 0 || returnAddresses.Length == 0 || document.TokenEndpointAuthMethod is not (null or NO_AUTHENTICATION))
            throw new RefusedException(Refusal.UnreadableClientMetadata);

        return new ClientMetadata(name, returnAddresses);
    }

    private async Task<byte[]> DownloadAsync(Uri document, CancellationToken cancellationToken)
    {
        HttpClient http = httpClients.CreateClient(HTTP_CLIENT_NAME);
        using HttpResponseMessage response = await http.GetAsync(document, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode != HttpStatusCode.OK)
            throw new HttpRequestException($"The document answered {(int)response.StatusCode}.");

        await using Stream content = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await content.ReadWithinAsync(MAX_DOCUMENT_BYTES, cancellationToken)
               ?? throw new HttpRequestException($"The document is larger than {MAX_DOCUMENT_BYTES} bytes.");
    }

    private sealed record ClientDocument(
        [property: JsonPropertyName("client_id")] string? ClientId,
        [property: JsonPropertyName("client_name")] string? ClientName,
        [property: JsonPropertyName("redirect_uris")] string?[]? RedirectUris,
        [property: JsonPropertyName("token_endpoint_auth_method")] string? TokenEndpointAuthMethod);
}
