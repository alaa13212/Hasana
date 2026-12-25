using System.Threading.RateLimiting;
using Hasana.Application.Forms;
using Hasana.Server.Apis.Extensions;
using Microsoft.AspNetCore.Http;

namespace Hasana.Server.Apis.Forms;

/// <summary>The connection of the current HTTP request, as a trusted proxy names it or else as the server sees it.</summary>
internal sealed class HttpVisitorConnection(IHttpContextAccessor accessor, PartitionedRateLimiter<string> reads) : IVisitorConnection
{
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
    public static PartitionedRateLimiter<string> LimitReads() => PartitionedRateLimiter.Create<string, string>(address =>
        RateLimitPartition.GetFixedWindowLimiter(address, _ => new FixedWindowRateLimiterOptions { PermitLimit = MAX_READS, Window = READ_WINDOW }));

    public bool TryRead()
    {
        using RateLimitLease lease = reads.AttemptAcquire(Address);
        return lease.IsAcquired;
    }
}
