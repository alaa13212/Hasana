using System.Net;
using System.Text;
using System.Text.Json;

namespace Hasana.RemoteService;

/// <summary>Sends a call as a JSON array of arguments and turns the envelope back into a value or an exception.</summary>
public sealed class RemoteServiceInvoker(HttpClient http, IEnumerable<IRemoteExceptionConverter> converters) : IRemoteServiceInvoker
{
    private readonly IRemoteExceptionConverter[] _converters = converters.ToArray();

    public async Task<TResult> InvokeAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken) =>
        (await AskAsync<TResult>(route, arguments, cancellationToken)).Value;

    public async Task<RemoteAnswer<TResult>> AskAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await SendAsync(route, arguments, cancellationToken);
        if (IsUtf8(response.Content) && await RemoteAnswerReader.ReadAsync<TResult>(await response.Content.ReadAsByteArrayAsync(cancellationToken), cancellationToken) is { } answer)
            return answer;

        RemoteEnvelope envelope = await ReadSuccessAsync(route, response, cancellationToken);
        if (envelope.Result is not { } result)
            throw new RemoteServiceException($"Remote call '{route}' returned no result.", (int)HttpStatusCode.OK);

        return new RemoteAnswer<TResult>(result.Deserialize<TResult>(RemoteJson.OPTIONS)!, null);
    }

    public async Task InvokeAsync(string route, JsonElement[] arguments, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await SendAsync(route, arguments, cancellationToken);
        await ReadSuccessAsync(route, response, cancellationToken);
    }

    private static bool IsUtf8(HttpContent content) => content.Headers.ContentType?.CharSet is not { } charset || charset.Trim('"').Equals(Encoding.UTF8.WebName, StringComparison.OrdinalIgnoreCase);

    private Task<HttpResponseMessage> SendAsync(string route, JsonElement[] arguments, CancellationToken cancellationToken) =>
        http.PostAsJsonAsync($"{RemoteRoutes.PREFIX}/{route}", arguments, RemoteJson.OPTIONS, cancellationToken);

    /// <summary>The envelope in <paramref name="response" />, whose refusal or fault is thrown.</summary>
    private async Task<RemoteEnvelope> ReadSuccessAsync(string route, HttpResponseMessage response, CancellationToken cancellationToken)
    {
        RemoteEnvelope envelope = await ReadEnvelopeAsync(route, response, cancellationToken);
        ThrowIfFailed(envelope, (int)response.StatusCode);
        return envelope;
    }

    /// <summary>The envelope in <paramref name="response" />; a too large call that something before Hasana refused without one reads as Hasana's own refusal.</summary>
    private async Task<RemoteEnvelope> ReadEnvelopeAsync(string route, HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        int status = (int)response.StatusCode;
        try
        {
            return await response.Content.ReadFromJsonAsync<RemoteEnvelope>(RemoteJson.OPTIONS, cancellationToken)
                   ?? throw new RemoteServiceException($"Remote call '{route}' returned an empty response.", status);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            if (response.StatusCode == HttpStatusCode.RequestEntityTooLarge && FindTooLargeError() is { } error)
                return new RemoteEnvelope { Status = RemoteStatus.Error, Error = error };

            throw new RemoteServiceException(response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Your session has ended. Sign in again.",
                HttpStatusCode.Forbidden => "You don't have permission to do this.",
                _ => $"Remote call '{route}' returned HTTP {status} without an envelope."
            }, status, innerException: ex);
        }
    }

    private RemoteError? FindTooLargeError()
    {
        RemoteCallTooLargeException tooLarge = new();
        foreach (IRemoteExceptionConverter converter in _converters)
        {
            if (converter.TryToError(tooLarge, out RemoteError? error))
                return error;
        }

        return null;
    }

    private void ThrowIfFailed(RemoteEnvelope envelope, int status)
    {
        if (envelope.Status == RemoteStatus.Ok)
            return;

        if (envelope is { Status: RemoteStatus.Error, Error: { } error })
        {
            foreach (IRemoteExceptionConverter converter in _converters)
            {
                if (converter.TryToException(error, out Exception? domain))
                    throw domain;
            }

            throw new RemoteServiceException($"The server refused with an unknown error '{error.Type}'.", status);
        }

        throw new RemoteServiceException(envelope.Message ?? "The remote call failed.", status, envelope.CorrelationId,
            envelope.Detail is null ? null : new Exception(envelope.Detail));
    }
}
