using Hasana.Server.Client.LiveUpdates;

namespace Hasana.Server.Apis.Tests;

/// <summary>A browser's network, which fails every request while it is broken.</summary>
public sealed class BreakableNetwork : DelegatingHandler
{
    private readonly ChangeSignal _failures = new();

    /// <summary>Whether requests fail before they reach the server.</summary>
    public bool IsBroken { get; set; }

    /// <summary>What the live updates on this network logged.</summary>
    internal ListLogger<ChangeFeed> Log { get; } = new();

    /// <summary>Waits for one request that opens a connection to fail.</summary>
    public Task WaitForFailureAsync() => _failures.WaitAsync();

    /// <summary>Fails when a request that opens a connection fails within a short quiet time.</summary>
    public Task AssertNoFailureAsync() => _failures.AssertNoneAsync();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!IsBroken)
            return await base.SendAsync(request, cancellationToken);

        if (request.RequestUri!.AbsolutePath.EndsWith("/negotiate", StringComparison.Ordinal))
            await _failures.SignalAsync();

        throw new HttpRequestException("The network is down.");
    }

    /// <summary>Leaves the network usable by the next connection.</summary>
    protected override void Dispose(bool disposing)
    {
    }
}
