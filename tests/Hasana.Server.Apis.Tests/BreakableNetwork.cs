using System.Collections.Concurrent;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Offline;

namespace Hasana.Server.Apis.Tests;

/// <summary>A browser's network, which fails every request while it is broken.</summary>
public sealed class BreakableNetwork : DelegatingHandler
{
    private readonly ChangeSignal _failures = new();
    private readonly ConcurrentQueue<string> _sent = new();

    /// <summary>Whether requests fail before they reach the server.</summary>
    public bool IsBroken { get; set; }

    /// <summary>While set, no request reaches the server until this completes.</summary>
    public TaskCompletionSource? Held { get; set; }

    /// <summary>What the browser's calls to Hasana found out about it, which the test says.</summary>
    public IConnection Hasana { get; } = new Connection(TimeProvider.System);

    /// <summary>What the live updates on this network logged.</summary>
    internal ListLogger<ChangeFeed> Log { get; } = new();

    /// <summary>Waits for one request that opens a connection to fail.</summary>
    public Task WaitForFailureAsync() => _failures.WaitAsync();

    /// <summary>Fails when a request that opens a connection fails within a short quiet time.</summary>
    public Task AssertNoFailureAsync() => _failures.AssertNoneAsync();

    /// <summary>Waits until <paramref name="texts" /> were all sent to the server.</summary>
    public async Task WaitForSentAsync(params string[] texts)
    {
        while (!texts.All(text => _sent.Any(sent => sent.Contains(text, StringComparison.Ordinal))))
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, TestContext.Current.CancellationToken);
    }

    /// <summary>How many requests sent to the server held <paramref name="text" />.</summary>
    public int CountSent(string text) => _sent.Count(sent => sent.Contains(text, StringComparison.Ordinal));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Content is { } content)
            _sent.Enqueue(await content.ReadAsStringAsync(cancellationToken));

        if (Held is { } held)
            await held.Task.WaitAsync(cancellationToken);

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
