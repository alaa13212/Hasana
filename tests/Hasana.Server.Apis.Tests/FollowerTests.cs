using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class FollowerTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private long _art;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        long project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Anyone_who_reads_a_task_follows_it_and_the_followers_are_listed_by_name_to_everyone()
    {
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");
        TestWorkspace.Member guest = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Guest));

        await omar.Followers.FollowTaskAsync(_task, Ct);
        await guest.Followers.FollowTaskAsync(_task, Ct);
        await guest.Followers.FollowTaskAsync(_task, Ct);

        TaskDetail seenByOmar = await omar.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(["Huda Karim", "Omar Haddad"], seenByOmar.Followers.Select(follower => follower.Name));
        Assert.Equal((true, false), (seenByOmar.IsFollowing, (await _mona.Tasks.GetTaskAsync(_task, Ct)).IsFollowing));
    }

    [Fact]
    public async Task A_follower_stops_following_and_stopping_again_changes_nothing()
    {
        await _mona.Followers.FollowTaskAsync(_task, Ct);

        await _mona.Followers.UnfollowTaskAsync(_task, Ct);
        await _mona.Followers.UnfollowTaskAsync(_task, Ct);

        TaskDetail task = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((false, 0), (task.IsFollowing, task.Followers.Count));
    }

    [Fact]
    public async Task A_task_a_person_cannot_read_cannot_be_followed()
    {
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member huda = await _workspace.AddPersonToAsync("Huda Karim", (engineering, TeamRole.Member));
        long secret = await huda.CreateProjectAsync("Reorg", (engineering, ProjectVisibility.Private));
        long task = await huda.QuickAddAsync(secret, "Plan the reorg");

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _mona.Followers.FollowTaskAsync(task, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _mona.Followers.UnfollowTaskAsync(TestWorkspace.UNKNOWN_ID, Ct));
    }
}
