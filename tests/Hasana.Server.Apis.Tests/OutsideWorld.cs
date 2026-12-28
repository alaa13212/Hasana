using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Apis.Tests;

/// <summary>What one test's calls to the server meet outside it: the time, the visitor's address, the kept files and every service in place of a real one.</summary>
internal sealed class OutsideWorld
{
    private static int _visitors;

    private readonly Lazy<FakeSignInProvider> _provider;
    private readonly Lazy<FakeClamAv> _scanner = new(() => new FakeClamAv());

    public FakeTimeProvider Clock { get; }

    /// <summary>The address every request comes from, another for each test.</summary>
    public IPAddress VisitorAddress { get; set; } = NextVisitorAddress();

    /// <summary>The files attached to tasks.</summary>
    public InMemoryAttachmentStorage Files { get; } = new();

    public FakeSignInProvider Provider => _provider.Value;

    public FakePictureHost ProviderPictures { get; } = new();

    public FakeGitHub GitHub { get; } = new();

    public FakeAsana Asana { get; } = new();

    public FakePushService Push { get; } = new();

    public FakeTurnstile Turnstile { get; } = new();

    public FakeSlack Slack { get; } = new();

    /// <summary>The emails sent by a server that sends any.</summary>
    public Outbox Outbox { get; } = new();

    public RecordingNoticeChannel Notices { get; } = new();

    public RecordingChangePublisher Changes { get; } = new();

    /// <summary>What the server warned of.</summary>
    public ServerLog Log { get; } = new(LogLevel.Warning);

    /// <summary>The daemon of a server that scans files.</summary>
    public FakeClamAv Scanner => _scanner.Value;

    public OutsideWorld(FakeTimeProvider clock)
    {
        Clock = clock;
        _provider = new Lazy<FakeSignInProvider>(() => new FakeSignInProvider(() => clock));
    }

    /// <summary>Gives up what still runs for the test.</summary>
    public void End()
    {
        Files.End();
        if (_scanner.IsValueCreated)
            _scanner.Value.Dispose();
    }

    /// <summary>An address no other test of this run was given.</summary>
    private static IPAddress NextVisitorAddress()
    {
        int number = Interlocked.Increment(ref _visitors);
        return new IPAddress([10, (byte)(number >> 16), (byte)(number >> 8), (byte)number]);
    }
}
