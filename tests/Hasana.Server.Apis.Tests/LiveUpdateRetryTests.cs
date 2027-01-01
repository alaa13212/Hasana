using Hasana.Application.LiveUpdates;
using Hasana.Server.Client.LiveUpdates;

namespace Hasana.Server.Apis.Tests;

public sealed class LiveUpdateRetryTests(PostgresContainer postgres) : IAsyncLifetime
{
    private readonly HubTrouble _hub = new();
    private readonly List<LiveItem> _tasks = new();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private IChangeFeed _feed = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, _hub.Configure);
        ArtCast cast = await ArtCast.StartAsync(_workspace);
        _mona = cast.Mona;
        long project = await _mona.CreateProjectAsync("Spring release", cast.ArtId);
        _feed = _workspace.Server.ChangeFeed(_mona.Browser);
        ChangeSignal added = new();
        await using IAsyncDisposable setup = await _feed.WatchAsync(new LiveItem(LiveItemKind.Project, project), added.SignalAsync);
        for (int number = 0; number < 3; number++)
            await added.HearAsync(async () => _tasks.Add(new LiveItem(LiveItemKind.Task, await _mona.QuickAddAsync(project, $"Frame {number}"))));

        await _feed.WatchAsync(new LiveItem(LiveItemKind.Drafts, _mona.Id), () => Task.CompletedTask);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(3));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();
}
