using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class BacklogHealthTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _backlog;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _backlog = await _mona.CreateBacklogAsync("Chores", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task It_counts_open_tasks_without_subtasks_and_ages_the_oldest_from_its_creation_for_every_reader()
    {
        long oldest = await _mona.QuickAddAsync(_backlog, "Oldest");
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(2));
        await _mona.QuickAddAsync(_backlog, "Newer");
        await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = oldest, Name = "Part" }, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(3));

        foreach (TestWorkspace.Member reader in new[] { _mona, _omar })
            Assert.Equal(new BacklogHealth(2, new OldestOpenTask(5, oldest, "Oldest"), 0, 14), await HealthAsync(reader, _backlog));
    }

    [Fact]
    public async Task Completed_tasks_count_while_within_the_Backlog_completion_window_and_an_empty_Backlog_has_no_oldest()
    {
        long done = await _mona.QuickAddAsync(_backlog, "Done");
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = done, Status = WorkStatus.Done }, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(14));

        Assert.Equal(new BacklogHealth(0, null, 1, 14), await HealthAsync(_mona, _backlog));

        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(new BacklogHealth(0, null, 0, 14), await HealthAsync(_mona, _backlog));
    }

    [Fact]
    public async Task A_Delivery_project_has_none()
    {
        long delivery = await _mona.CreateProjectAsync("Release", _art);

        Assert.Null(await HealthAsync(_mona, delivery));
    }

    private async Task<BacklogHealth?> HealthAsync(TestWorkspace.Member member, long projectId) =>
        (await _workspace.Server.Api<IProjectOverviewService>(member.Browser).GetOverviewAsync(projectId, Ct)).Health;
}
