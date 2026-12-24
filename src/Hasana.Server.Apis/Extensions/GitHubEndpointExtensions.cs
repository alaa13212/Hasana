using System.Threading.RateLimiting;
using Hasana.Application.GitHub;
using Hasana.Domain.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Server.Apis.Extensions;

public static class GitHubEndpointExtensions
{
    /// <summary>How many deliveries are in memory at a time.</summary>
    internal const int MAX_DELIVERIES = 4;

    /// <summary>The largest delivery GitHub sends.</summary>
    internal const int MAX_DELIVERY_BYTES = 25 * 1024 * 1024;

    private const string EVENT_HEADER = "X-GitHub-Event";
    private const string SIGNATURE_HEADER = "X-Hub-Signature-256";

    /// <summary>How many more deliveries wait, unread, for a place in memory.</summary>
    private const int MAX_WAITING_DELIVERIES = 100;

    /// <summary>How long a delivery waits for a place in memory.</summary>
    internal static readonly TimeSpan WAIT_LIMIT = TimeSpan.FromSeconds(3);

    /// <summary>How long a sender may take over a delivery's body.</summary>
    internal static readonly TimeSpan READ_LIMIT = TimeSpan.FromSeconds(10);

    /// <summary>Maps the address GitHub delivers webhooks to, open to anyone and answering only what the app signed.</summary>
    public static IEndpointRouteBuilder MapGitHubWebhooks(this IEndpointRouteBuilder endpoints)
    {
        ConcurrencyLimiter places = new(new ConcurrencyLimiterOptions { PermitLimit = MAX_DELIVERIES, QueueLimit = MAX_WAITING_DELIVERIES });
        endpoints.MapPost(GitHubRoutes.WEBHOOKS, (Func<HttpContext, Task<IResult>>)(http => ReceiveAsync(http, places))).AllowAnonymous();
        return endpoints;
    }

    private static async Task<IResult> ReceiveAsync(HttpContext http, RateLimiter places)
    {
        IGitHubWebhooks webhooks = http.RequestServices.GetRequiredService<IGitHubWebhooks>();
        if (!await webhooks.IsExpectedAsync(Signature(http), http.RequestAborted))
            return Results.Unauthorized();
        if (http.Request.ContentLength > MAX_DELIVERY_BYTES)
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

        IReadOnlyList<long>? tracked;
        using (RateLimitLease? place = await FindPlaceAsync(http, places))
        {
            if (place is not { IsAcquired: true })
            {
                http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(GitHubEndpointExtensions))
                    .LogWarning("GitHub: a delivery was turned away because {Places} others were being read; its change shows at the next read of open pull requests.", MAX_DELIVERIES);
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            }

            try
            {
                if (await ReadBodyAsync(http) is not { } body)
                    return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

                tracked = await webhooks.FindTrackedAsync(new GitHubDelivery(http.Request.Headers[EVENT_HEADER].ToString(), Signature(http), body), http.RequestAborted);
            }
            catch (OperationCanceledException) when (!http.RequestAborted.IsCancellationRequested)
            {
                return Results.StatusCode(StatusCodes.Status408RequestTimeout);
            }
        }

        if (tracked is null)
            return Results.Unauthorized();

        await webhooks.RefreshAsync(tracked, CancellationToken.None);
        return Results.Accepted();
    }

    private static string Signature(HttpContext http) => http.Request.Headers[SIGNATURE_HEADER].ToString();

    /// <summary>A place in memory for the delivery, or null when none came free in time.</summary>
    private static async Task<RateLimitLease?> FindPlaceAsync(HttpContext http, RateLimiter places)
    {
        using CancellationTokenSource limit = new(WAIT_LIMIT, http.RequestServices.GetRequiredService<TimeProvider>());
        using CancellationTokenSource waiting = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, http.RequestAborted);
        try
        {
            return await places.AcquireAsync(cancellationToken: waiting.Token);
        }
        catch (OperationCanceledException) when (!http.RequestAborted.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>The body of the delivery, or null when it is larger than GitHub sends.</summary>
    private static async Task<ReadOnlyMemory<byte>?> ReadBodyAsync(HttpContext http)
    {
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
            size.MaxRequestBodySize = MAX_DELIVERY_BYTES;

        using CancellationTokenSource limit = new(READ_LIMIT, http.RequestServices.GetRequiredService<TimeProvider>());
        using CancellationTokenSource reading = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, http.RequestAborted);
        return await http.Request.Body.ReadInPlaceWithinAsync((int)(http.Request.ContentLength ?? MAX_DELIVERY_BYTES), reading.Token);
    }
}
