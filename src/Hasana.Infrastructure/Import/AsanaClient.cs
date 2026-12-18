using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

internal sealed class AsanaClient(IHttpClientFactory clients, TimeProvider clock) : IAsanaClient
{
    public const string HTTP_CLIENT_NAME = "Asana";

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
            foreach (JsonNode? record in page.Records)
                records.Add(record?.DeepClone());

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
        HttpResponseMessage response = await TrySendAsync(new HttpRequestMessage(HttpMethod.Get, address), HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        ThrowUnlessAnswered(response, "an attached file");
        return await response.Content.ReadAsStreamAsync(cancellationToken);
    }

    private async Task<JsonObject> SendAsync(AsanaRequest request, CancellationToken cancellationToken)
    {
        HttpRequestMessage message = new(HttpMethod.Get, API_ROOT + request.Path);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", request.Token);
        using HttpResponseMessage response = await TrySendAsync(message, HttpCompletionOption.ResponseContentRead, cancellationToken);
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

    private async Task<HttpResponseMessage> TrySendAsync(HttpRequestMessage message, HttpCompletionOption completion, CancellationToken cancellationToken)
    {
        try
        {
            return await clients.CreateClient(HTTP_CLIENT_NAME).SendAsync(message, completion, cancellationToken);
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
        {
            RetryConditionHeaderValue? retry = response.Headers.RetryAfter;
            throw new AsanaException(AsanaFault.Limited, message) { RetryAfter = retry?.Delta ?? retry?.Date - clock.GetUtcNow() ?? DEFAULT_RETRY_AFTER };
        }

        throw new AsanaException(response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => AsanaFault.TokenRefused,
            HttpStatusCode.BadRequest => AsanaFault.Rejected,
            HttpStatusCode.PaymentRequired or HttpStatusCode.Forbidden or HttpStatusCode.NotFound => AsanaFault.Unavailable,
            _ => AsanaFault.Unreachable,
        }, message);
    }

    private static AsanaException Unreadable(AsanaRequest request) => new(AsanaFault.Unreachable, $"Asana answered {request.Path} in a shape Hasana does not read.");
}
