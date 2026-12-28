using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Network;

namespace Hasana.Infrastructure.Import;

internal sealed class AsanaClient(IHttpClientFactory clients, IHostResolver resolver, TimeProvider clock) : IAsanaClient
{
    public const string HTTP_CLIENT_NAME = "Asana";

    /// <summary>The name of the <see cref="HttpClient" /> that downloads files.</summary>
    public const string FILE_HTTP_CLIENT_NAME = "AsanaFiles";

    private const string API_ROOT = "https://app.asana.com/api/1.0/";
    private const int PAGE_SIZE = 100;
    private static readonly TimeSpan DEFAULT_RETRY_AFTER = TimeSpan.FromMinutes(1);

    public async Task<JsonArray> ReadListAsync(AsanaRequest request, CancellationToken cancellationToken)
    {
        JsonArray records = new();
        string? offset = null;
        do
        {
            AsanaPage page = await ReadPageAsync(request, offset, cancellationToken);
            page.AddTo(records);
            offset = page.Next;
        }
        while (offset is not null);

        return records;
    }

    public async Task<AsanaPage> ReadPageAsync(AsanaRequest request, string? offset, CancellationToken cancellationToken)
    {
        List<(string, string)> page = [("limit", PAGE_SIZE.ToInvariantString())];
        if (offset is not null)
            page.Add(("offset", offset));

        JsonObject answer = await SendAsync(request with { Path = QueryStrings.Append(request.Path, page) }, cancellationToken);
        JsonArray records = answer["data"] as JsonArray ?? throw Unreadable(request);
        return new AsanaPage(records, answer["next_page"]?["offset"]?.GetValue<string>());
    }

    public async Task<JsonObject> ReadAsync(AsanaRequest request, CancellationToken cancellationToken) =>
        (await SendAsync(request, cancellationToken))["data"] as JsonObject ?? throw Unreadable(request);

    public async Task<Stream> DownloadAsync(Uri address, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await TrySendAsync(() => resolver.GetPublicAsync(clients.CreateClient(FILE_HTTP_CLIENT_NAME), address, cancellationToken), cancellationToken);
        }
        catch (AddressNotPublicException exception)
        {
            throw new AsanaException(AsanaFault.Unavailable, $"An attached file on {address.Host} is at no public https address.", exception);
        }
        catch (SocketException exception)
        {
            throw new AsanaException(AsanaFault.Unreachable, $"The host of an attached file on {address.Host} cannot be found.", exception);
        }

        ThrowUnlessAnswered(response, "an attached file");
        return await response.Content.ReadAsStreamAsync(cancellationToken);
    }

    private async Task<JsonObject> SendAsync(AsanaRequest request, CancellationToken cancellationToken)
    {
        HttpRequestMessage message = new(HttpMethod.Get, API_ROOT + request.Path);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", request.Token);
        using HttpResponseMessage response = await TrySendAsync(() => clients.CreateClient(HTTP_CLIENT_NAME).SendAsync(message, cancellationToken), cancellationToken);
        ThrowUnlessAnswered(response, request.Path);
        try
        {
            return JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken)) as JsonObject ?? throw Unreadable(request);
        }
        catch (JsonException exception)
        {
            throw new AsanaException(AsanaFault.Unreachable, $"Asana answered {request.Path} with no JSON.", exception);
        }
    }

    private async Task<HttpResponseMessage> TrySendAsync(Func<Task<HttpResponseMessage>> send, CancellationToken cancellationToken)
    {
        try
        {
            return await send();
        }
        catch (Exception exception) when (exception is HttpRequestException || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new AsanaException(AsanaFault.Unreachable, "Asana did not answer.", exception);
        }
    }

    private void ThrowUnlessAnswered(HttpResponseMessage response, string asked)
    {
        if (response.IsSuccessStatusCode)
            return;

        string message = string.Create(CultureInfo.InvariantCulture, $"Asana answered {(int)response.StatusCode} to {asked}.");
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
            throw new AsanaException(AsanaFault.Limited, message) { RetryAfter = response.Headers.RetryAfter.PauseFrom(clock.GetUtcNow()) ?? DEFAULT_RETRY_AFTER };

        throw new AsanaException(response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => AsanaFault.TokenRefused,
            HttpStatusCode.BadRequest => AsanaFault.Rejected,
            HttpStatusCode.PaymentRequired => AsanaFault.NotInPlan,
            HttpStatusCode.Forbidden or HttpStatusCode.NotFound => AsanaFault.Unavailable,
            _ => AsanaFault.Unreachable,
        }, message);
    }

    private static AsanaException Unreadable(AsanaRequest request) => new(AsanaFault.Unreachable, $"Asana answered {request.Path} in a shape Hasana does not read.");
}
