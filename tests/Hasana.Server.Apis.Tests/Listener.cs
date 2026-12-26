using System.Net;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Offline;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hasana.Server.Apis.Tests;

/// <summary>A browser of <paramref name="Test" /> holding <paramref name="Cookies" /> that listens for live updates.</summary>
internal sealed record Listener(CookieContainer Cookies, CallingTest Test)
{
    public Action OnSessionEnded { get; init; } = () => { };

    public IConnection Hasana { get; init; } = new Connection(TimeProvider.System);

    public ILogger<ChangeFeed> Logger { get; init; } = NullLogger<ChangeFeed>.Instance;
}
