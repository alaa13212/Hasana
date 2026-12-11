using System.Net;
using System.Text.Json;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.AspNetCore.SignalR.Client;

namespace Hasana.Server.Apis.Tests;

public sealed class LiveUpdateTests(PostgresContainer postgres, RedisContainer redis) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _omar = await _workspace.AddPersonToAsync("Omar Haddad", (art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_task_added_by_one_member_reaches_another_watching_the_project()
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new ChangedItem(ChangeKind.Project, _project), signal.SignalAsync);

        await _mona.QuickAddAsync(_project, "Sketch the hero");

        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_status_change_reaches_a_member_watching_the_task_and_nobody_watching_another_task()
    {
        long sketch = await _mona.QuickAddAsync(_project, "Sketch the hero");
        long ink = await _mona.QuickAddAsync(_project, "Ink the hero");
        ChangeSignal onSketch = new();
        ChangeSignal onInk = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_omar.Browser);
        await using IAsyncDisposable sketchWatch = await feed.WatchAsync(new ChangedItem(ChangeKind.Task, sketch), onSketch.SignalAsync);
        await using IAsyncDisposable inkWatch = await feed.WatchAsync(new ChangedItem(ChangeKind.Task, ink), onInk.SignalAsync);

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = sketch, Status = WorkStatus.InProgress }, Ct);

        await onSketch.WaitAsync();
        await onInk.AssertNoneAsync();
    }

    [Fact]
    public async Task A_subtask_added_to_a_task_reaches_a_member_watching_the_task()
    {
        long parent = await _mona.QuickAddAsync(_project, "Sketch the hero");
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new ChangedItem(ChangeKind.Task, parent), signal.SignalAsync);

        await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Pose" }, Ct);

        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_section_added_to_a_project_reaches_a_member_watching_the_project()
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new ChangedItem(ChangeKind.Project, _project), signal.SignalAsync);

        await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _project, Name = "Design" }, Ct);

        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_member_who_stopped_watching_hears_nothing_more()
    {
        ChangeSignal signal = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_omar.Browser);
        IAsyncDisposable watch = await feed.WatchAsync(new ChangedItem(ChangeKind.Project, _project), signal.SignalAsync);
        await using IAsyncDisposable other = await feed.WatchAsync(new ChangedItem(ChangeKind.Task, 0), new ChangeSignal().SignalAsync);

        await watch.DisposeAsync();
        await _mona.QuickAddAsync(_project, "Sketch the hero");

        await signal.AssertNoneAsync();
    }

    [Fact]
    public async Task A_browser_that_is_not_signed_in_cannot_connect()
    {
        await using HubConnection connection = _workspace.Server.Connect(new CookieContainer());

        await Assert.ThrowsAnyAsync<HttpRequestException>(() => connection.StartAsync(Ct));
    }

    [Fact]
    public async Task With_a_Redis_address_a_change_on_one_web_container_reaches_a_member_on_another()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres, HasanaServer.Redis(redis.Address));
        HasanaServer second = workspace.AddServer(HasanaServer.Redis(redis.Address));

        await (await ChangeWatchedOnAsync(workspace, second)).WaitAsync();
    }

    [Fact]
    public async Task Without_a_Redis_address_a_change_stays_on_its_own_web_container()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        HasanaServer second = workspace.AddServer();

        await (await ChangeWatchedOnAsync(workspace, second)).AssertNoneAsync();
    }

    [Fact]
    public async Task A_message_carries_only_the_identity_of_the_changed_item()
    {
        await using HubConnection connection = _workspace.Server.Connect(_omar.Browser);
        TaskCompletionSource<JsonElement> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<JsonElement>(LiveUpdateMessages.CHANGED, received.SetResult);
        await connection.StartAsync(Ct);
        await connection.InvokeAsync(LiveUpdateMessages.WATCH, new ChangedItem(ChangeKind.Project, _project), Ct);

        await _mona.QuickAddAsync(_project, "Sketch the hero");

        JsonElement message = await received.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        Assert.Equal(["id", "kind"], message.EnumerateObject().Select(property => property.Name.ToLowerInvariant()).Order());
        Assert.Equal(_project, message.GetProperty("id").GetInt64());
    }

    /// <summary>Has a member of <paramref name="workspace" /> add a task in a project that another member watches through <paramref name="second" />; the watcher's signal.</summary>
    private static async Task<ChangeSignal> ChangeWatchedOnAsync(TestWorkspace workspace, HasanaServer second)
    {
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        TestWorkspace.Member omar = await workspace.AddPersonToAsync("Omar Haddad", (art, TeamRole.Member));
        long project = await mona.CreateProjectAsync("Spring release", art);
        ChangeSignal signal = new();
        await second.ChangeFeed(omar.Browser).WatchAsync(new ChangedItem(ChangeKind.Project, project), signal.SignalAsync);

        await mona.QuickAddAsync(project, "Sketch the hero");
        return signal;
    }
}
