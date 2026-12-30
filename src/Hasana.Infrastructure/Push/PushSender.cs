using System.Net;
using System.Text.Encodings.Web;
using System.Text.Json;
using Hasana.Application.Agents;
using Hasana.Domain.Push;
using Hasana.Infrastructure.Extensions;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Push;

internal sealed class PushSender(IHttpClientFactory clients, IPushKeys keys, PushHosts hosts, IConfiguredAddress address, TimeProvider clock, ILogger<PushSender> logger) : IPushSender
{
    /// <summary>The name of the <see cref="HttpClient" /> that reaches push services.</summary>
    public const string HTTP_CLIENT_NAME = "Push";

    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(10);

    /// <summary>How long a push service keeps a message for a device that is off.</summary>
    private static readonly TimeSpan LIFETIME = TimeSpan.FromDays(1);

    private static readonly JsonSerializerOptions JSON = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public async Task<PushOutcome> SendAsync(PushDevice device, PushMessage message, CancellationToken cancellationToken)
    {
        string host = new Uri(device.Address!).Host;
        if (address.FindPushContact() is not { } from)
        {
            logger.LogWarning("Push message dropped: the install has no https address set.");
            return new PushOutcome(PushResult.Refused);
        }

        if (!hosts.Allows(device.Address!) || await keys.FindSigningKeysAsync(cancellationToken) is not { } signing)
        {
            logger.LogWarning("Push message dropped: the service at Host={Host} is not allowed or the key pair cannot be read.", host);
            return new PushOutcome(PushResult.Refused);
        }

        using CancellationTokenSource timeout = new(TIMEOUT, clock);
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            await PostAsync(new Parcel(device, message, signing, from), stop.Token);
            return new PushOutcome(PushResult.Taken);
        }
        catch (PushServiceClientException exception)
        {
            PushOutcome outcome = OutcomeOf(exception);
            if (outcome.Result == PushResult.Refused)
                logger.LogWarning("Push service at Host={Host} refused a message with Status={Status}.", host, (int)exception.StatusCode);

            return outcome;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning("Push service at Host={Host} could not be reached. Reason={Reason}", host, exception.Message);
            return new PushOutcome(PushResult.Trouble, Reason: exception.Message);
        }
    }

    private async Task PostAsync(Parcel parcel, CancellationToken cancellationToken)
    {
        (PushDevice device, PushMessage message, PushSigningKeys signing, string from) = parcel;
        PushSubscription target = new() { Endpoint = device.Address };
        target.SetKey(PushEncryptionKeyName.P256DH, device.PublicKey);
        target.SetKey(PushEncryptionKeyName.Auth, device.Secret);
        using VapidAuthentication authentication = new(signing.PublicKey, signing.PrivateKey);
        authentication.Subject = from;

        PushServiceClient service = new(clients.CreateClient(HTTP_CLIENT_NAME)) { AutoRetryAfter = false };
        Lib.Net.Http.WebPush.PushMessage content = new(JsonSerializer.Serialize(message, JSON)) { TimeToLive = (int)LifetimeOf(message).TotalSeconds };
        await service.RequestPushMessageDeliveryAsync(target, content, authentication, VapidAuthenticationScheme.Vapid, cancellationToken);
    }

    /// <summary>How long the push service is to keep <paramref name="message" />: until it is of no more use, at most <see cref="LIFETIME" />.</summary>
    private TimeSpan LifetimeOf(PushMessage message)
    {
        TimeSpan left = message.EndsAt - clock.GetUtcNow() ?? LIFETIME;
        return left < TimeSpan.Zero ? TimeSpan.Zero : left < LIFETIME ? left : LIFETIME;
    }

    private PushOutcome OutcomeOf(PushServiceClientException exception) => exception.StatusCode switch
    {
        HttpStatusCode.NotFound or HttpStatusCode.Gone => new PushOutcome(PushResult.Gone),
        HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout or >= HttpStatusCode.InternalServerError => new PushOutcome(PushResult.Trouble, (exception.Headers?.RetryAfter).PauseFrom(clock.GetUtcNow()), $"status {(int)exception.StatusCode}"),
        _ => new PushOutcome(PushResult.Refused),
    };

    private sealed record Parcel(PushDevice Device, PushMessage Message, PushSigningKeys Signing, string Contact);
}
