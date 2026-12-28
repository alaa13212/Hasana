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

    /// <summary>How many redirects a download may take.</summary>
    public const int MAX_DOWNLOAD_REDIRECTS = 5;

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
        Uri asked = address;
        for (int redirects = 0; redirects <= MAX_DOWNLOAD_REDIRECTS; redirects++)
        {
            await CheckPublicAsync(asked, cancellationToken);
            HttpResponseMessage response = await TrySendAsync(
                () => clients.CreateClient(FILE_HTTP_CLIENT_NAME).GetAsync(asked, HttpCompletionOption.ResponseHeadersRead, cancellationToken), cancellationToken);
            if (!response.StatusCode.IsRedirect() || response.Headers.Location is not { } next)
            {
                ThrowUnlessAnswered(response, "an attached file");
                return await response.Content.ReadAsStreamAsync(cancellationToken);
            }

            response.Dispose();
            asked = new Uri(asked, next);
        }

        throw new AsanaException(AsanaFault.Unavailable, "The address of an attached file redirects too many times.");
    }

    /// <summary>Throws <see cref="AsanaException" /> unless <paramref name="address" /> is an https address of a public host.</summary>
    private async Task CheckPublicAsync(Uri address, CancellationToken cancellationToken)
    {
        if (address.Scheme != Uri.UriSchemeHttps)
            throw new AsanaException(AsanaFault.Unavailable, $"The address of an attached file on {address.Host} is not https.");

        try
        {
            await resolver.ResolvePublicAsync(address.DnsSafeHost, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new AsanaException(AsanaFault.Unavailable, $"The address of an attached file on {address.Host} is not public.", exception);
        }
        catch (SocketException exception)
        {
            throw new AsanaException(AsanaFault.Unreachable, $"The host {address.Host} of an attached file cannot be found.", exception);
        }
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
