using System.Net;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Apis.Tests;

/// <summary>What one test's calls to the server meet outside it: the time, the visitor's address, the kept files and every service in place of a real one.</summary>
internal sealed class OutsideWorld
{
    private static int _visitors;

    private readonly Lazy<FakeSignInProvider> _provider;

    public FakeTimeProvider Clock { get; }

    /// <summary>The address every request comes from, another for each test.</summary>
    public IPAddress VisitorAddress { get; set; } = NextVisitorAddress();

    /// <summary>The files attached to tasks.</summary>
    public InMemoryAttachmentStorage Files { get; } = new();

    public FakeSignInProvider Provider => _provider.Value;

    public FakeGitHub GitHub { get; } = new();

    public FakeAsana Asana { get; } = new();

    public FakePushService Push { get; } = new();

    public FakeTurnstile Turnstile { get; } = new();

    public FakeSlack Slack { get; } = new();

    public OutsideWorld(FakeTimeProvider clock)
    {
        Clock = clock;
        _provider = new Lazy<FakeSignInProvider>(() => new FakeSignInProvider(() => clock));
    }

    /// <summary>An address no other test of this run was given.</summary>
    private static IPAddress NextVisitorAddress()
    {
        int number = Interlocked.Increment(ref _visitors);
        return new IPAddress([10, (byte)(number >> 16), (byte)(number >> 8), (byte)number]);
    }
}
