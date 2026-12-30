using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     The push services answering Hasana's messages in-process: they check who signed each message, and take it, answer it as the test says, or
///     never answer.
/// </summary>
internal sealed class FakePushService : HttpMessageHandler
{
    private readonly ConcurrentQueue<(string Address, byte[] Body)> _taken = new();
    private int _asked;

    /// <summary>The status every message is answered with; null to take it.</summary>
    public HttpStatusCode? Refusal { get; set; }

    /// <summary>The one device whose messages <see cref="Refusal" /> answers; null for every device.</summary>
    public FakePushDevice? RefusedDevice { get; set; }

    /// <summary>How long a refusal asks to wait.</summary>
    public TimeSpan? RetryAfter { get; set; }

    /// <summary>Whether no message is ever answered.</summary>
    public bool IsSilent { get; set; }

    /// <summary>The one device whose messages are answered while <see cref="IsSilent" />; null for none.</summary>
    public FakePushDevice? AnsweredDevice { get; set; }

    /// <summary>How many messages reached the services, taken or not.</summary>
    public int Asked => Volatile.Read(ref _asked);

    /// <summary>How long the services were told to keep each message they took, oldest first.</summary>
    public ConcurrentQueue<TimeSpan> Lifetimes { get; } = new();

    /// <summary>The keys and contacts that signed the messages.</summary>
    public ConcurrentBag<(string Key, string? Contact)> Signers { get; } = new();

    /// <summary>The messages taken for <paramref name="device" />, oldest first, as it reads them.</summary>
    public IReadOnlyList<JsonObject> MessagesOf(FakePushDevice device) =>
        _taken.Where(message => message.Address == device.Address).Select(message => JsonNode.Parse(device.Decrypt(message.Body))!.AsObject()).ToList();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _asked);
        if (IsSilent && AnsweredDevice?.Address != request.RequestUri!.OriginalString)
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken);
        if (Refusal is { } status && (RefusedDevice is null || RefusedDevice.Address == request.RequestUri!.OriginalString))
        {
            HttpResponseMessage refusal = new(status);
            if (RetryAfter is { } wait)
                refusal.Headers.RetryAfter = new(wait);

            return refusal;
        }

        if (!IsSigned(request) || !request.Headers.Contains("TTL") || !request.Content!.Headers.ContentEncoding.Contains("aes128gcm"))
            return new HttpResponseMessage(HttpStatusCode.Forbidden);

        Lifetimes.Enqueue(TimeSpan.FromSeconds(int.Parse(Assert.Single(request.Headers.GetValues("TTL")), CultureInfo.InvariantCulture)));
        _taken.Enqueue((request.RequestUri!.OriginalString, await request.Content.ReadAsByteArrayAsync(cancellationToken)));
        return new HttpResponseMessage(HttpStatusCode.Created);
    }

    /// <summary>Whether the request carries a VAPID token for its own service, signed with the key it names.</summary>
    private bool IsSigned(HttpRequestMessage request)
    {
        if (request.Headers.Authorization is not { Scheme: "vapid", Parameter: { } parameter })
            return false;

        Dictionary<string, string> parts = parameter.Split(',', StringSplitOptions.TrimEntries).Select(part => part.Split('=', 2)).ToDictionary(part => part[0], part => part[1]);
        string[] token = parts["t"].Split('.');
        byte[] key = Base64Url.DecodeFromChars(parts["k"]);
        using ECDsa signer = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = key[1..33], Y = key[33..] } });
        JsonElement claims = JsonDocument.Parse(Base64Url.DecodeFromChars(token[1])).RootElement;
        Signers.Add((parts["k"], claims.TryGetProperty("sub", out JsonElement contact) ? contact.GetString() : null));
        return claims.GetProperty("aud").GetString() == request.RequestUri!.GetLeftPart(UriPartial.Authority)
               && signer.VerifyData(Encoding.ASCII.GetBytes($"{token[0]}.{token[1]}"), Base64Url.DecodeFromChars(token[2]), HashAlgorithmName.SHA256);
    }
}
