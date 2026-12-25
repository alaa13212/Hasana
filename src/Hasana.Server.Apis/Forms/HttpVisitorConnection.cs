using System.Threading.RateLimiting;
using Hasana.Application.Forms;
using Hasana.Domain.Forms;
using Hasana.Server.Apis.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Forms;

/// <summary>The connection of the current HTTP request, as a trusted proxy names it or else as the server sees it.</summary>
internal sealed class HttpVisitorConnection(
    IHttpContextAccessor accessor,
    PartitionedRateLimiter<string> reads,
    [FromKeyedServices(HttpVisitorConnection.UPLOADS)] PartitionedRateLimiter<string> uploads) : IVisitorConnection
{
    /// <summary>The key of the service that counts the files of every connection.</summary>
    public const string UPLOADS = "uploads";

    /// <summary>How many files one connection adds within <see cref="OutsideSending.LIMITED_OVER" />, as many as all its requests take, counted by each web container for itself.</summary>
    internal const int MAX_UPLOADS = OutsideSending.MAX_PER_CONNECTION * OutsideSending.MAX_FILES;

    /// <summary>How many reads one connection makes within <see cref="READ_WINDOW" />, counted by each web container for itself.</summary>
    internal const int MAX_READS = 120;

    /// <summary>Stands for every connection without an address, such as one over a Unix socket.</summary>
    private const string WITHOUT_ADDRESS = "none";

    private static readonly TimeSpan READ_WINDOW = TimeSpan.FromMinutes(1);

    public string Address
    {
        get
        {
            HttpContext http = accessor.HttpContext ?? throw new InvalidOperationException("A visitor's connection exists only inside an HTTP request.");
            return http.Connection.RemoteIpAddress is { } address ? address.OfConnection().ToString() : WITHOUT_ADDRESS;
        }
    }

    /// <summary>What counts the reads of every connection.</summary>
    public static PartitionedRateLimiter<string> LimitReads() => Limit(new FixedWindowRateLimiterOptions { PermitLimit = MAX_READS, Window = READ_WINDOW });

    /// <summary>What counts the files of every connection.</summary>
    public static PartitionedRateLimiter<string> LimitUploads() => Limit(new FixedWindowRateLimiterOptions { PermitLimit = MAX_UPLOADS, Window = OutsideSending.LIMITED_OVER });

    public bool TryRead() => TryTake(reads);

    public bool TryUpload() => TryTake(uploads);

    private static PartitionedRateLimiter<string> Limit(FixedWindowRateLimiterOptions options) =>
        PartitionedRateLimiter.Create<string, string>(address => RateLimitPartition.GetFixedWindowLimiter(address, _ => options));

    private bool TryTake(PartitionedRateLimiter<string> limiter)
    {
        using RateLimitLease lease = limiter.AttemptAcquire(Address);
        return lease.IsAcquired;
    }
}
