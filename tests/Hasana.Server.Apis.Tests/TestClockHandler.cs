using Hasana.Domain.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>Stamps every outgoing test HTTP request with the test's current clock time.</summary>
internal sealed class TestClockHandler(TimeProvider clock) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Remove(ScopedTimeProvider.HEADER);
        request.Headers.Add(ScopedTimeProvider.HEADER, clock.GetUtcNow().UtcTicks.ToInvariantString());
        return base.SendAsync(request, cancellationToken);
    }
}
